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

static constexpr const char* STATUS_PATH       = "sdmc:/ultimate/autoupdater/update_status.txt";
static constexpr const char* RICH_STATUS_PATH  = "sdmc:/ultimate/autoupdater/status.json";
static constexpr const char* RICH_STATUS_ALT   = "sdmc:/config/switch_updater/status.json";
static constexpr const char* FTPSRV_CONFIG     = "sdmc:/config/ftpsrv/config.ini";
static constexpr const char* HEARTBEAT_PATH    = "sdmc:/ultimate/autoupdater/smash_heartbeat.txt";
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

struct SwitchUpdateEntry {
    std::string name;
    std::string installed;
    std::string latest;
    std::string status;
    std::string updateType;
    std::string wifiSafe;     // "safe" | "caution" | "unsafe" | "unknown"
    std::string wifiLabel;    // "Low" | "Caution" | "High / Offline" | "Unknown"
    std::string wifiWarning;
    std::string displayLine;
};

struct SmashUpdateEntry {
    std::string name;
    std::string kind;       // "plugin" | "gamebanana"
    std::string installed;
    std::string latest;
    std::string status;
    std::string gbId;
    bool updateAvailable = false;
    std::string wifiSafe;     // "safe" | "caution" | "unsafe" | "unknown"
    std::string wifiLabel;    // "Wi-Fi Safe" | "Caution" | "Wi-Fi Unsafe" | "Unknown"
    std::string wifiWarning;
};

inline bool isUnsafeOrHigh(const std::string& level) {
    return level == "unsafe" || level == "high";
}

struct RichStatus {
    bool present = false;
    std::string lastChecked;
    std::string lastCheckedUtc;
    std::string ftpEndpoint;
    int linkedGbCount = 0;
    std::vector<std::string> switchUpdates;
    std::vector<SwitchUpdateEntry> switchUpdateEntries;
    std::vector<SmashUpdateEntry> smashUpdates;
    std::vector<SmashUpdateEntry> linkedGameBanana;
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
            if (!val.empty()) { st.lastChecked = val; hasLastChecked = true; }
        } else if (key == "status") {
            if (!val.empty()) explicitStatus = toUpper(val);
        } else if (key == "item") {
            if (!val.empty()) st.items.push_back(val);
        } else if (key == "link") {
            if (!val.empty()) st.linkRaw = val;
        } else if (key == "last_pinged") {
            if (!val.empty()) { st.lastPinged = val; hasLastPinged = true; }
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

// ---------------- v1.4.0: minimal JSON helpers for status.json ----------------
inline std::string jsonUnescape(const std::string& s) {
    std::string out;
    out.reserve(s.size());
    for (size_t i = 0; i < s.size(); ++i) {
        if (s[i] == '\\' && i + 1 < s.size()) {
            char n = s[++i];
            if (n == '"' || n == '\\' || n == '/') out.push_back(n);
            else if (n == 'n') out.push_back(' ');
            else if (n == 't') out.push_back(' ');
            else if (n == 'r') {}
            else out.push_back(n);
        } else {
            out.push_back(s[i]);
        }
    }
    return out;
}

inline std::string jsonStr(const std::string& json, const std::string& key) {
    const std::string needle = "\"" + key + "\"";
    size_t pos = json.find(needle);
    while (pos != std::string::npos) {
        size_t i = pos + needle.size();
        while (i < json.size() && std::isspace(static_cast<unsigned char>(json[i]))) ++i;
        if (i < json.size() && json[i] == ':') {
            ++i;
            while (i < json.size() && std::isspace(static_cast<unsigned char>(json[i]))) ++i;
            if (i < json.size() && json[i] == '"') {
                ++i;
                std::string raw;
                bool esc = false;
                while (i < json.size()) {
                    char c = json[i++];
                    if (esc) { raw.push_back('\\'); raw.push_back(c); esc = false; }
                    else if (c == '\\') esc = true;
                    else if (c == '"') return jsonUnescape(raw);
                    else raw.push_back(c);
                }
            }
            return "";
        }
        pos = json.find(needle, pos + needle.size());
    }
    return "";
}

inline int jsonInt(const std::string& json, const std::string& key, int defVal = 0) {
    const std::string needle = "\"" + key + "\"";
    size_t pos = json.find(needle);
    while (pos != std::string::npos) {
        size_t i = pos + needle.size();
        while (i < json.size() && std::isspace(static_cast<unsigned char>(json[i]))) ++i;
        if (i < json.size() && json[i] == ':') {
            ++i;
            while (i < json.size() && std::isspace(static_cast<unsigned char>(json[i]))) ++i;
            int val = 0;
            if (std::sscanf(json.c_str() + i, "%d", &val) == 1) return val;
            return defVal;
        }
        pos = json.find(needle, pos + needle.size());
    }
    return defVal;
}

inline bool jsonBool(const std::string& json, const std::string& key, bool defVal = false) {
    const std::string needle = "\"" + key + "\"";
    size_t pos = json.find(needle);
    while (pos != std::string::npos) {
        size_t i = pos + needle.size();
        while (i < json.size() && std::isspace(static_cast<unsigned char>(json[i]))) ++i;
        if (i < json.size() && json[i] == ':') {
            ++i;
            while (i < json.size() && std::isspace(static_cast<unsigned char>(json[i]))) ++i;
            if (json.compare(i, 4, "true") == 0) return true;
            if (json.compare(i, 5, "false") == 0) return false;
            return defVal;
        }
        pos = json.find(needle, pos + needle.size());
    }
    return defVal;
}

inline std::string extractJsonArray(const std::string& json, const std::string& key) {
    const std::string needle = "\"" + key + "\"";
    size_t pos = json.find(needle);
    while (pos != std::string::npos) {
        size_t i = pos + needle.size();
        while (i < json.size() && std::isspace(static_cast<unsigned char>(json[i]))) ++i;
        if (i < json.size() && json[i] == ':') {
            ++i;
            while (i < json.size() && std::isspace(static_cast<unsigned char>(json[i]))) ++i;
            if (i < json.size() && json[i] == '[') {
                size_t start = i;
                int depth = 0;
                bool inStr = false, esc = false;
                for (; i < json.size(); ++i) {
                    char c = json[i];
                    if (inStr) {
                        if (esc) esc = false;
                        else if (c == '\\') esc = true;
                        else if (c == '"') inStr = false;
                    } else {
                        if (c == '"') inStr = true;
                        else if (c == '[') ++depth;
                        else if (c == ']') {
                            --depth;
                            if (depth == 0) return json.substr(start, i - start + 1);
                        }
                    }
                }
            }
            return "";
        }
        pos = json.find(needle, pos + needle.size());
    }
    return "";
}

inline std::vector<std::string> splitJsonObjects(const std::string& arr) {
    std::vector<std::string> out;
    int depth = 0;
    size_t start = std::string::npos;
    bool inStr = false, esc = false;
    for (size_t i = 0; i < arr.size(); ++i) {
        char c = arr[i];
        if (inStr) {
            if (esc) esc = false;
            else if (c == '\\') esc = true;
            else if (c == '"') inStr = false;
        } else {
            if (c == '"') inStr = true;
            else if (c == '{') {
                if (depth == 0) start = i;
                ++depth;
            } else if (c == '}') {
                --depth;
                if (depth == 0 && start != std::string::npos) {
                    out.push_back(arr.substr(start, i - start + 1));
                    start = std::string::npos;
                }
            }
        }
    }
    return out;
}

inline RichStatus parseRichStatusJson(const std::string& json) {
    RichStatus rs;
    if (json.empty()) return rs;
    rs.present = true;
    rs.lastChecked = jsonStr(json, "last_checked");
    rs.lastCheckedUtc = jsonStr(json, "last_checked_utc");
    rs.ftpEndpoint = jsonStr(json, "ftp_endpoint");
    rs.linkedGbCount = jsonInt(json, "linked_gb_count", 0);

    for (const auto& obj : splitJsonObjects(extractJsonArray(json, "switch_updates"))) {
        SwitchUpdateEntry e;
        e.name = jsonStr(obj, "name");
        if (e.name.empty()) continue;
        e.installed = jsonStr(obj, "installed");
        e.latest = jsonStr(obj, "latest");
        e.status = jsonStr(obj, "status");
        e.updateType = jsonStr(obj, "update_type");
        e.wifiSafe = toLower(jsonStr(obj, "wifi_safe"));
        e.wifiLabel = jsonStr(obj, "wifi_label");
        e.wifiWarning = jsonStr(obj, "wifi_warning");
        std::string line = e.name;
        if (!e.installed.empty() || !e.latest.empty()) {
            line += ": " + (e.installed.empty() ? "?" : e.installed) + " -> " + (e.latest.empty() ? "?" : e.latest);
        }
        if (!e.updateType.empty()) line += " [" + e.updateType + "]";
        if (!e.wifiLabel.empty()) line += " {" + e.wifiLabel + "}";
        e.displayLine = line;
        rs.switchUpdates.push_back(line);
        rs.switchUpdateEntries.push_back(e);
    }

    for (const auto& obj : splitJsonObjects(extractJsonArray(json, "smash_updates"))) {
        SmashUpdateEntry e;
        e.name = jsonStr(obj, "name");
        if (e.name.empty()) continue;
        e.kind = jsonStr(obj, "kind");
        e.installed = jsonStr(obj, "installed");
        e.latest = jsonStr(obj, "latest");
        e.status = jsonStr(obj, "status");
        e.gbId = jsonStr(obj, "gb_id");
        e.updateAvailable = jsonBool(obj, "update_available", true);
        e.wifiSafe = toLower(jsonStr(obj, "wifi_safe"));
        e.wifiLabel = jsonStr(obj, "wifi_label");
        e.wifiWarning = jsonStr(obj, "wifi_warning");
        rs.smashUpdates.push_back(e);
    }

    for (const auto& obj : splitJsonObjects(extractJsonArray(json, "linked_gamebanana"))) {
        SmashUpdateEntry e;
        e.name = jsonStr(obj, "name");
        if (e.name.empty()) continue;
        e.kind = "gamebanana";
        e.installed = jsonStr(obj, "installed");
        e.latest = jsonStr(obj, "latest");
        e.status = jsonStr(obj, "status");
        e.gbId = jsonStr(obj, "gb_id");
        e.updateAvailable = jsonBool(obj, "update_available", false);
        e.wifiSafe = toLower(jsonStr(obj, "wifi_safe"));
        e.wifiLabel = jsonStr(obj, "wifi_label");
        e.wifiWarning = jsonStr(obj, "wifi_warning");
        rs.linkedGameBanana.push_back(e);
    }

    return rs;
}

inline RichStatus readRichStatus() {
    for (const char* path : { RICH_STATUS_PATH, RICH_STATUS_ALT }) {
        std::ifstream f(path, std::ios::in | std::ios::binary);
        if (f.is_open()) {
            std::ostringstream oss;
            oss << f.rdbuf();
            return parseRichStatusJson(oss.str());
        }
    }
    return RichStatus{};
}

// Reads ONLY the configured port from sdmc:/config/ftpsrv/config.ini (fallback 5000).
// Never reads or exposes user/pass credentials.
inline int readFtpsrvPort() {
    std::ifstream f(FTPSRV_CONFIG, std::ios::in | std::ios::binary);
    if (!f.is_open()) return 5000;
    std::string rawLine;
    while (std::getline(f, rawLine)) {
        std::string line = trim(rawLine);
        if (line.empty() || line[0] == '#' || line[0] == ';' || line[0] == '[') continue;
        size_t eq = line.find('=');
        if (eq == std::string::npos) continue;
        std::string key = toLower(trim(line.substr(0, eq)));
        if (key == "port") {
            std::string val = trim(line.substr(eq + 1));
            int p = std::atoi(val.c_str());
            if (p > 0 && p <= 65535) return p;
        }
    }
    return 5000;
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


static constexpr const char* INSTALL_REQUEST_PATH = "sdmc:/ultimate/autoupdater/install_request.txt";
static constexpr const char* INSTALL_STATUS_PATH  = "sdmc:/ultimate/autoupdater/install_status.txt";

struct InstallStatus {
    bool present = false;
    std::string state;         // pending | in_progress | downloading | uploading | done | error
    std::string requestId;
    std::string currentItem;
    int completed = 0;
    int total = 0;
    int percent = -1;
    std::string message;
    std::string skippedCore;
    std::string skippedLarge;
    std::string updatedUtc;

    bool isActive() const {
        return state == "in_progress" || state == "downloading" || state == "uploading";
    }
    bool isPending() const {
        return state == "pending";
    }
    std::string signature() const {
        return state + "|" + requestId + "|" + currentItem + "|" +
               std::to_string(completed) + "/" + std::to_string(total) + "|" +
               std::to_string(percent) + "|" + message + "|" + skippedCore + "|" + skippedLarge;
    }
};

inline bool isCoreUpdateItem(const std::string& name, const std::string& updateType = "") {
    const std::string n = toLower(name);
    const std::string u = toLower(updateType);
    if (n.find("atmosphere") != std::string::npos ||
        n.find("atmosph\xc3\xa8re") != std::string::npos ||
        n.find("hekate") != std::string::npos ||
        n.find("ftpsrv") != std::string::npos ||
        n.find("sys-patch") != std::string::npos ||
        n.find("sigpatch") != std::string::npos ||
        n.find("sysmodule") != std::string::npos ||
        n.find("missioncontrol") != std::string::npos ||
        n.find("ldn_mitm") != std::string::npos ||
        n.find("sys-clk") != std::string::npos ||
        n.find("sys-con") != std::string::npos ||
        n.find("emuiibo") != std::string::npos ||
        n.find("switchupdater") != std::string::npos ||
        n.find("switch auto-updater") != std::string::npos) {
        return true;
    }
    if (u.find("hekate") != std::string::npos ||
        u.find("cfw") != std::string::npos ||
        u.find("sysmodule") != std::string::npos ||
        u.find("patch") != std::string::npos) {
        return true;
    }
    return false;
}

inline InstallStatus readInstallStatus(const char* path = INSTALL_STATUS_PATH) {
    InstallStatus st;
    std::ifstream in(path);
    if (!in.is_open()) return st;
    st.present = true;
    std::string line;
    while (std::getline(in, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        const size_t eq = line.find('=');
        if (eq == std::string::npos) continue;
        const std::string k = toLower(trim(line.substr(0, eq)));
        const std::string v = trim(line.substr(eq + 1));
        if (k == "state") st.state = toLower(v);
        else if (k == "request_id") st.requestId = v;
        else if (k == "current_item") st.currentItem = v;
        else if (k == "completed") st.completed = std::atoi(v.c_str());
        else if (k == "total") st.total = std::atoi(v.c_str());
        else if (k == "percent") st.percent = std::atoi(v.c_str());
        else if (k == "message") st.message = v;
        else if (k == "skipped_core") st.skippedCore = v;
        else if (k == "skipped_large") st.skippedLarge = v;
        else if (k == "updated_utc") st.updatedUtc = v;
    }
    return st;
}

} // namespace updater
