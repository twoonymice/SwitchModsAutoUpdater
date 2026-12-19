#pragma once

#include <algorithm>
#include <cctype>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <ctime>
#include <fstream>
#include <sstream>
#include <string>
#include <vector>

namespace updater {

static constexpr const char* STATUS_PATH    = "sdmc:/ultimate/autoupdater/update_status.txt";
static constexpr const char* HEARTBEAT_PATH = "sdmc:/ultimate/autoupdater/smash_heartbeat.txt";
static constexpr int64_t STALE_AFTER_MINUTES = 120;
static constexpr int64_t HEARTBEAT_ACTIVE_WINDOW_SECS = 10;

enum class OverallState {
    Missing,
    UpToDate,
    UpdateNeeded
};

enum class LinkState {
    Unknown,
    Ok,
    Stale,
    Offline
};

struct UpdaterStatus {
    OverallState state = OverallState::Missing;
    std::string lastChecked = "unknown";
    LinkState linkState = LinkState::Unknown;
    std::string linkRaw;
    std::string lastPinged = "never";
    std::vector<std::string> items;
};

struct HeartbeatStatus {
    bool present = false;
    bool active = false;
    uint64_t counter = 0;
    int64_t timestamp = 0;
    int64_t ageSecs = -1;
    std::string summary = "Inactive (no file)";
};

inline std::string trim(const std::string& s) {
    size_t start = 0;
    while (start < s.size() && std::isspace(static_cast<unsigned char>(s[start]))) ++start;
    size_t end = s.size();
    while (end > start && std::isspace(static_cast<unsigned char>(s[end - 1]))) --end;
    return s.substr(start, end - start);
}

inline std::string toUpper(std::string s) {
    for (char& c : s) c = static_cast<char>(std::toupper(static_cast<unsigned char>(c)));
    return s;
}

inline std::string toLower(std::string s) {
    for (char& c : s) c = static_cast<char>(std::tolower(static_cast<unsigned char>(c)));
    return s;
}

inline std::string stripInlineComment(const std::string& line) {
    size_t pos = line.find(" #");
    if (pos != std::string::npos) return line.substr(0, pos);
    pos = line.find("\t#");
    if (pos != std::string::npos) return line.substr(0, pos);
    return line;
}

// Parses "YYYY-MM-DD HH:MM AM/PM EST/EDT" -> minutes since epoch (approximate monotonic comparison)
inline bool parseEasternMinutes(const std::string& s, int64_t& outMins) {
    int year = 0, mon = 0, day = 0, hour = 0, min = 0;
    char ampm[4] = {0};
    if (std::sscanf(s.c_str(), "%d-%d-%d %d:%d %2s", &year, &mon, &day, &hour, &min, ampm) < 6) {
        return false;
    }
    if (year < 2000 || mon < 1 || mon > 12 || day < 1 || day > 31 || hour < 1 || hour > 12 || min < 0 || min > 59) {
        return false;
    }
    std::string ap = toUpper(ampm);
    if (ap == "AM") {
        if (hour == 12) hour = 0;
    } else if (ap == "PM") {
        if (hour != 12) hour += 12;
    } else {
        return false;
    }
    // Days since 2000-01-01 using civil-from-days formula
    int y = year - (mon <= 2 ? 1 : 0);
    int era = (y >= 0 ? y : y - 399) / 400;
    int yoe = y - era * 400;
    int m_adj = mon + (mon > 2 ? -3 : 9);
    int doy = (153 * m_adj + 2) / 5 + day - 1;
    int doe = yoe * 365 + yoe / 4 - yoe / 100 + doy;
    int64_t days = static_cast<int64_t>(era) * 146097 + doe;
    outMins = days * 1440 + hour * 60 + min;
    return true;
}

inline UpdaterStatus parseStatusText(const std::string& text) {
    UpdaterStatus st;
    st.state = OverallState::UpToDate;

    std::string explicitStatus;
    bool hasLastChecked = false;
    bool hasLastPinged = false;

    std::istringstream iss(text);
    std::string rawLine;
    bool firstLine = true;
    while (std::getline(iss, rawLine)) {
        if (firstLine) {
            firstLine = false;
            // Strip UTF-8 BOM if present
            if (rawLine.size() >= 3 &&
                static_cast<unsigned char>(rawLine[0]) == 0xEF &&
                static_cast<unsigned char>(rawLine[1]) == 0xBB &&
                static_cast<unsigned char>(rawLine[2]) == 0xBF) {
                rawLine.erase(0, 3);
            }
        }
        std::string line = trim(rawLine);
        if (line.empty() || line[0] == '#') continue;
        line = trim(stripInlineComment(line));
        if (line.empty()) continue;

        size_t eq = line.find('=');
        if (eq == std::string::npos) continue;

        std::string key = toLower(trim(line.substr(0, eq)));
        std::string val = trim(line.substr(eq + 1));

        if (key == "last_checked") {
            if (!val.empty()) {
                st.lastChecked = val;
                hasLastChecked = true;
            }
        } else if (key == "status") {
            if (!val.empty()) explicitStatus = toUpper(val);
        } else if (key == "item") {
            if (!val.empty()) st.items.push_back(val);
        } else if (key == "link") {
            if (!val.empty()) st.linkRaw = val;
        } else if (key == "last_pinged") {
            if (!val.empty()) {
                st.lastPinged = val;
                hasLastPinged = true;
            }
        }
    }

    if (!hasLastChecked) st.lastChecked = "unknown";
    if (!hasLastPinged) st.lastPinged = "never";

    if (explicitStatus == "UP_TO_DATE" || st.items.empty()) {
        st.state = OverallState::UpToDate;
    } else if (explicitStatus == "UPDATE_NEEDED") {
        st.state = OverallState::UpdateNeeded;
    } else {
        st.state = st.items.empty() ? OverallState::UpToDate : OverallState::UpdateNeeded;
    }

    // Determine LinkState
    std::string linkUp = toUpper(st.linkRaw);
    if (linkUp.empty()) {
        st.linkState = LinkState::Unknown;
    } else if (linkUp.rfind("OFFLINE", 0) == 0) {
        st.linkState = LinkState::Offline;
    } else if (linkUp.rfind("OK", 0) == 0) {
        st.linkState = LinkState::Ok;
        int64_t checkedMins = 0, pingedMins = 0;
        if (parseEasternMinutes(st.lastChecked, checkedMins) &&
            parseEasternMinutes(st.lastPinged, pingedMins)) {
            if (checkedMins - pingedMins > STALE_AFTER_MINUTES) {
                st.linkState = LinkState::Stale;
            }
        }
    } else {
        st.linkState = LinkState::Unknown;
    }

    return st;
}

inline UpdaterStatus readUpdaterStatus() {
    std::ifstream f(STATUS_PATH, std::ios::in | std::ios::binary);
    if (!f.is_open()) {
        UpdaterStatus missing;
        missing.state = OverallState::Missing;
        return missing;
    }
    std::ostringstream oss;
    oss << f.rdbuf();
    return parseStatusText(oss.str());
}

inline HeartbeatStatus readHeartbeatStatus(uint64_t prevCounter, bool hasPrevCounter, int64_t nowUnix) {
    HeartbeatStatus hb;
    std::ifstream f(HEARTBEAT_PATH, std::ios::in | std::ios::binary);
    if (!f.is_open()) {
        hb.present = false;
        hb.active = false;
        hb.summary = "Inactive (no heartbeat file)";
        return hb;
    }
    std::string line;
    std::getline(f, line);
    line = trim(line);
    if (line.empty()) {
        hb.present = true;
        hb.active = false;
        hb.summary = "Inactive (empty)";
        return hb;
    }

    unsigned long long cnt = 0;
    long long ts = 0;
    int parsed = std::sscanf(line.c_str(), "%llu %lld", &cnt, &ts);
    if (parsed < 1) {
        hb.present = true;
        hb.active = false;
        hb.summary = "Unreadable";
        return hb;
    }

    hb.present = true;
    hb.counter = static_cast<uint64_t>(cnt);
    hb.timestamp = static_cast<int64_t>(ts);

    bool counterAdvanced = hasPrevCounter && (hb.counter != prevCounter);
    if (parsed >= 2 && hb.timestamp > 0 && nowUnix > 0) {
        int64_t diff = nowUnix - hb.timestamp;
        if (diff < 0) diff = -diff;
        hb.ageSecs = diff;
        hb.active = counterAdvanced || (diff <= HEARTBEAT_ACTIVE_WINDOW_SECS);
        if (hb.active) {
            hb.summary = "ACTIVE (Smash running)";
        } else if (diff < 60) {
            hb.summary = "Idle (" + std::to_string(diff) + "s ago)";
        } else if (diff < 3600) {
            hb.summary = "Idle (" + std::to_string(diff / 60) + "m ago)";
        } else {
            hb.summary = "Idle (" + std::to_string(diff / 3600) + "h ago)";
        }
    } else {
        hb.active = counterAdvanced;
        hb.summary = hb.active ? "ACTIVE (Smash running)" : ("Idle (tick #" + std::to_string(hb.counter) + ")");
    }
    return hb;
}

inline std::vector<std::string> wrapText(const std::string& text, size_t maxChars) {
    std::vector<std::string> lines;
    if (text.size() <= maxChars) {
        lines.push_back(text);
        return lines;
    }
    size_t pos = 0;
    while (pos < text.size()) {
        if (text.size() - pos <= maxChars) {
            lines.push_back(text.substr(pos));
            break;
        }
        size_t breakPos = text.rfind(' ', pos + maxChars);
        if (breakPos == std::string::npos || breakPos <= pos) {
            breakPos = pos + maxChars;
            lines.push_back(text.substr(pos, maxChars));
            pos = breakPos;
        } else {
            lines.push_back(text.substr(pos, breakPos - pos));
            pos = breakPos + 1;
        }
    }
    return lines;
}

} // namespace updater
