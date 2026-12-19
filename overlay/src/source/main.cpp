#define TESLA_INIT_IMPL
#include <tesla.hpp>
#include "status_parser.hpp"

#include <algorithm>
#include <atomic>
#include <cstdio>
#include <sys/stat.h>
#include <dirent.h>
#include <strings.h>
#include <ctime>
#include <string>
#include <vector>

namespace {

static std::atomic<bool> g_requestRefresh{false};

static int64_t currentSwitchUnixTime() {
    u64 ts = 0;
    if (R_SUCCEEDED(timeGetCurrentTime(TimeType_UserSystemClock, &ts)) && ts > 0) {
        return static_cast<int64_t>(ts);
    }
    return static_cast<int64_t>(std::time(nullptr));
}

// Troubleshooting hint shown in the overlay when the PC <-> Switch Wi-Fi link is not healthy.
// Returns an empty string when the link is OK (nothing to troubleshoot).
static std::string troubleshootHint(const updater::UpdaterStatus& st) {
    static const char* kNotConnected =
        "Not connected \xE2\x80\x94 make sure your PC and Switch are on the same Wi-Fi (or hotspot) and ftpsrv is running.";
    static const char* kStale =
        "Link is stale \xE2\x80\x94 reconnect your PC and Switch to the same Wi-Fi and run a check.";
    if (st.state == updater::OverallState::Missing) {
        return kNotConnected;  // update_status.txt missing
    }
    switch (st.linkState) {
        case updater::LinkState::Offline:
        case updater::LinkState::Unknown:
            return kNotConnected;
        case updater::LinkState::Stale:
            return kStale;
        case updater::LinkState::Ok:
        default:
            return "";
    }
}

static std::string linkLabel(const updater::UpdaterStatus& st) {
    switch (st.linkState) {
        case updater::LinkState::Ok:
            return st.linkRaw.empty() ? "OK" : st.linkRaw;
        case updater::LinkState::Stale:
            return st.linkRaw.empty() ? "STALE" : ("STALE - " + st.linkRaw);
        case updater::LinkState::Offline:
            return "OFFLINE";
        case updater::LinkState::Unknown:
        default:
            return st.linkRaw.empty() ? "UNKNOWN" : st.linkRaw;
    }
}


// ---------------------------------------------------------------------------
// Console info writer (v1.2.0): whenever the overlay opens, write a tiny 100%
// local SD file sdmc:/ultimate/autoupdater/console_info.txt with the Switch
// firmware (HOS) version, the Atmosphère version and a timestamp.
// The PC app reads this file (Wi-Fi FTP or SD card) for its firmware badges and
// compatibility checks. Local SD card writes only - zero network calls.
// ---------------------------------------------------------------------------
static std::string g_consoleInfoSummary;

static std::string readHosVersion() {
    SetSysFirmwareVersion fw = {};
    if (R_FAILED(setsysGetFirmwareVersion(&fw))) return "unknown";
    char buf[32];
    std::snprintf(buf, sizeof(buf), "%u.%u.%u", static_cast<unsigned>(fw.major),
                  static_cast<unsigned>(fw.minor), static_cast<unsigned>(fw.micro));
    return buf;
}

// Atmosphère reports its version through ExosphereApiVersion (config item 65000):
// bits 56-63 major, 48-55 minor, 40-47 micro.
static std::string readAtmosphereVersion() {
    u64 v = 0;
    if (R_FAILED(splGetConfig(static_cast<SplConfigItem>(65000), &v)) || v == 0) return "unknown";
    char buf[32];
    std::snprintf(buf, sizeof(buf), "%u.%u.%u", static_cast<unsigned>((v >> 56) & 0xFF),
                  static_cast<unsigned>((v >> 48) & 0xFF), static_cast<unsigned>((v >> 40) & 0xFF));
    return buf;
}

static void writeConsoleInfo() {
    const std::string hos = readHosVersion();
    const std::string ams = readAtmosphereVersion();
    g_consoleInfoSummary = "FW " + hos + " | AMS " + ams;

    mkdir("sdmc:/ultimate", 0777);              // ok if it already exists
    mkdir("sdmc:/ultimate/autoupdater", 0777);  // ok if it already exists

    const int64_t now = currentSwitchUnixTime();
    char stamp[32] = "unknown";
    const std::time_t t = static_cast<std::time_t>(now);
    std::tm tmv = {};
    if (localtime_r(&t, &tmv) != nullptr) {
        std::strftime(stamp, sizeof(stamp), "%Y-%m-%d %H:%M:%S", &tmv);
    }

    FILE* f = std::fopen("sdmc:/ultimate/autoupdater/console_info.txt", "w");
    if (f == nullptr) return;
    std::fprintf(f, "hos_version=%s\nams_version=%s\ntimestamp=%s\nunix_time=%lld\nwritten_by=SwitchUpdater.ovl\n",
                 hos.c_str(), ams.c_str(), stamp, static_cast<long long>(now));
    std::fclose(f);
}


// ---------------------------------------------------------------------------
// Daybreak firmware reminder (v1.2.0): scan sdmc:/firmware/ for staged firmware
// folders that contain .nca files. Local SD card reads only.
// ---------------------------------------------------------------------------
static bool dirHasNca(const std::string& dir) {
    DIR* d = opendir(dir.c_str());
    if (d == nullptr) return false;
    bool found = false;
    while (struct dirent* e = readdir(d)) {
        const std::string n = e->d_name;
        if (n.size() > 4 && strcasecmp(n.c_str() + n.size() - 4, ".nca") == 0) { found = true; break; }
    }
    closedir(d);
    return found;
}

// Returns staged firmware folder names (e.g. "23.6.0"), sorted.
static std::vector<std::string> findStagedFirmware() {
    std::vector<std::string> out;
    DIR* d = opendir("sdmc:/firmware/");
    if (d == nullptr) return out;
    while (struct dirent* e = readdir(d)) {
        const std::string n = e->d_name;
        if (n == "." || n == "..") continue;
        if (dirHasNca("sdmc:/firmware/" + n)) out.push_back(n);
    }
    closedir(d);
    if (out.empty() && dirHasNca("sdmc:/firmware/")) out.push_back("");  // .nca files directly in /firmware/
    std::sort(out.begin(), out.end());
    return out;
}


// ---------------------------------------------------------------------------
// "Request PC Check" (v1.2.0): writes a tiny local flag file
// sdmc:/ultimate/autoupdater/check_request.txt. The PC app polls for it (over
// Wi-Fi FTP or a plugged-in SD card), deletes it and runs Check for Updates,
// which publishes the refreshed update_status.txt back to the Switch.
// Local SD card writes only - zero network calls from the Switch.
// ---------------------------------------------------------------------------
static const char* kCheckRequestPath = "sdmc:/ultimate/autoupdater/check_request.txt";

static bool checkRequestPending() {
    struct stat st = {};
    return stat(kCheckRequestPath, &st) == 0;
}

static bool writeCheckRequest() {
    mkdir("sdmc:/ultimate", 0777);
    mkdir("sdmc:/ultimate/autoupdater", 0777);
    const int64_t now = currentSwitchUnixTime();
    char stamp[32] = "unknown";
    const std::time_t t = static_cast<std::time_t>(now);
    std::tm tmv = {};
    if (localtime_r(&t, &tmv) != nullptr) {
        std::strftime(stamp, sizeof(stamp), "%Y-%m-%d %H:%M:%S", &tmv);
    }
    FILE* f = std::fopen(kCheckRequestPath, "w");
    if (f == nullptr) return false;
    std::fprintf(f, "requested\ntimestamp=%s\nunix_time=%lld\nrequested_by=SwitchUpdater.ovl\n",
                 stamp, static_cast<long long>(now));
    std::fclose(f);
    return true;
}

// ---------------------------------------------------------------------------
// D-Pad-only controls (v1.3.2).
//   D-Pad Up / Down : move the selection (snappy, handled by libtesla).
//   Hold D-Pad Right (~0.6 s): activate the focused action (Refresh Status / Request PC Check).
//   Hold D-Pad Left  (~0.6 s): back / close the overlay.
//   A, B, X, Y and the analog sticks never navigate, select, or confirm.
// A live hold progress bar is drawn in the footer while Left/Right is held; releasing
// early cancels; after firing, the direction must be released before it can fire again.
// ---------------------------------------------------------------------------
static constexpr u64 kDpadHoldNs = 600'000'000ULL;       // 0.6 s
static constexpr u64 kDpadConfirmNs = 1'400'000'000ULL;  // confirmation text duration

enum class DpadHoldDir { None, Left, Right };

struct DpadHoldState {
    DpadHoldDir dir = DpadHoldDir::None;
    u64 startNs = 0;
    bool fired = false;
    float progress = 0.0f;
    std::string confirm;
    u64 confirmUntilNs = 0;
};
static DpadHoldState g_hold;

static void resetHold() {
    g_hold.dir = DpadHoldDir::None;
    g_hold.fired = false;
    g_hold.progress = 0.0f;
}

static std::string holdBar(float progress) {
    constexpr int n = 10;
    if (progress < 0.0f) progress = 0.0f;
    if (progress > 1.0f) progress = 1.0f;
    const int filled = static_cast<int>(progress * n + 0.5f);
    std::string bar = "[";
    for (int i = 0; i < n; ++i) bar += (i < filled) ? "#" : "-";
    bar += "]";
    return bar;
}

// OverlayFrame subclass that paints the D-Pad footer (and the live hold progress bar)
// over libtesla's default "B Back / A OK" footer.
class DpadOverlayFrame : public tsl::elm::OverlayFrame {
public:
    DpadOverlayFrame(const std::string& title, const std::string& subtitle)
        : tsl::elm::OverlayFrame(title, subtitle) {}

    virtual void draw(tsl::gfx::Renderer* renderer) override {
        tsl::elm::OverlayFrame::draw(renderer);
        const s32 fbH = tsl::cfg::FramebufferHeight;
        const s32 fbW = tsl::cfg::FramebufferWidth;
        // Repaint the footer strip with the frame background colour.
        renderer->drawRect(0, fbH - 72, fbW, 72, renderer->a(tsl::defaultBackgroundColor));
        if (ult::useBottomLine)
            renderer->drawRect(15, fbH - 73, fbW - 30, 1, renderer->a(tsl::bottomSeparatorColor));

        const tsl::Color textCol  = tsl::Color(0xD, 0xD, 0xD, 0xF);
        const tsl::Color warnCol  = tsl::Color(0xF, 0xC, 0x3, 0xF);
        const tsl::Color okCol    = tsl::Color(0x4, 0xF, 0x6, 0xF);
        const tsl::Color trackCol = tsl::Color(0x4, 0x4, 0x4, 0xF);
        const tsl::Color fillCol  = tsl::Color(0x4, 0xA, 0xF, 0xF);
        const s32 x = 30;
        const u64 now = armTicksToNs(armGetSystemTick());

        if (g_hold.dir != DpadHoldDir::None) {
            const bool right = g_hold.dir == DpadHoldDir::Right;
            std::string label = right ? "Hold D-Pad Right " : "Hold D-Pad Left ";
            label += holdBar(g_hold.progress);
            char pct[48];
            if (g_hold.fired) {
                if (!g_hold.confirm.empty() && now < g_hold.confirmUntilNs)
                    std::snprintf(pct, sizeof(pct), "  %s", g_hold.confirm.c_str());
                else
                    std::snprintf(pct, sizeof(pct), "  release to use again");
            } else {
                const float left = 0.6f * (1.0f - g_hold.progress);
                std::snprintf(pct, sizeof(pct), " %3d%%  %.1fs left",
                              static_cast<int>(g_hold.progress * 100.0f + 0.5f), left);
            }
            label += pct;
            renderer->drawString(label, false, x, fbH - 40, 19,
                                 renderer->a(g_hold.fired ? okCol : warnCol));
            // Smooth filling bar
            const s32 bx = x, by = fbH - 28, bw = fbW - 2 * x - 20, bh = 8;
            renderer->drawRect(bx, by, bw, bh, renderer->a(trackCol));
            const s32 fw = static_cast<s32>(bw * g_hold.progress);
            if (fw > 0) renderer->drawRect(bx, by, fw, bh, renderer->a(g_hold.fired ? okCol : fillCol));
        } else if (!g_hold.confirm.empty() && now < g_hold.confirmUntilNs) {
            renderer->drawString(g_hold.confirm + "!", false, x, fbH - 40, 20, renderer->a(okCol));
            renderer->drawString("D-Pad only: Up/Down Navigate | Hold Right Select | Hold Left Back",
                                 false, x, fbH - 16, 14, renderer->a(textCol));
        } else {
            renderer->drawString("D-Pad only:  Up/Down Navigate", false, x, fbH - 42, 18, renderer->a(textCol));
            renderer->drawString("Hold Right 0.6s Select/Toggle | Hold Left 0.6s Back/Close",
                                 false, x, fbH - 18, 15, renderer->a(textCol));
        }
    }
};

class SwitchUpdaterGui : public tsl::Gui {
private:
    updater::UpdaterStatus m_status;
    updater::HeartbeatStatus m_heartbeat;
    uint64_t m_lastHbCounter = 0;
    bool m_hasLastHbCounter = false;
    u64 m_lastAutoRefreshTick = 0;

    tsl::elm::ListItem* m_lastCheckedItem = nullptr;
    tsl::elm::ListItem* m_wifiLinkItem = nullptr;
    tsl::elm::ListItem* m_lastPingedItem = nullptr;
    tsl::elm::ListItem* m_heartbeatItem = nullptr;
    tsl::elm::ListItem* m_refreshItem = nullptr;
    tsl::elm::ListItem* m_requestItem = nullptr;

    void reloadData() {
        m_status = updater::readUpdaterStatus();
        m_heartbeat = updater::readHeartbeatStatus(
            m_lastHbCounter, m_hasLastHbCounter, currentSwitchUnixTime());
        if (m_heartbeat.present) {
            m_lastHbCounter = m_heartbeat.counter;
            m_hasLastHbCounter = true;
        }
        m_lastAutoRefreshTick = armGetSystemTick();
    }

    void updateDynamicValues() {
        if (m_lastCheckedItem) m_lastCheckedItem->setValue(m_status.lastChecked);
        if (m_wifiLinkItem)    m_wifiLinkItem->setValue(linkLabel(m_status));
        if (m_lastPingedItem)  m_lastPingedItem->setValue(m_status.lastPinged);
        if (m_heartbeatItem)   m_heartbeatItem->setValue(m_heartbeat.summary);
    }

public:
    SwitchUpdaterGui() {
        reloadData();
    }

    virtual tsl::elm::Element* createUI() override {
        auto* frame = new DpadOverlayFrame("Switch Auto-Updater", g_consoleInfoSummary.empty() ? "v1.2.0" : ("v1.2.0  " + g_consoleInfoSummary));
        auto* list = new tsl::elm::List();

        // Big clear status banner
        list->addItem(new tsl::elm::CustomDrawer([this](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
            tsl::Color bgColor;
            tsl::Color borderColor;
            tsl::Color titleColor;
            std::string headline;
            std::string subtitle;

            if (m_status.state == updater::OverallState::UpdateNeeded) {
                bgColor     = tsl::Color(0x5, 0x1, 0x1, 0xC);
                borderColor = tsl::Color(0xF, 0x3, 0x3, 0xF);
                titleColor  = tsl::Color(0xF, 0x4, 0x4, 0xF);
                headline    = "UPDATE NEEDED";
                subtitle    = std::to_string(m_status.items.size()) +
                              (m_status.items.size() == 1 ? " update pending" : " updates pending");
            } else if (m_status.state == updater::OverallState::UpToDate) {
                bgColor     = tsl::Color(0x1, 0x4, 0x2, 0xC);
                borderColor = tsl::Color(0x3, 0xD, 0x5, 0xF);
                titleColor  = tsl::Color(0x4, 0xF, 0x6, 0xF);
                headline    = "No update required thus far";
                subtitle    = "All tracked mods & CFW are up to date";
            } else {
                bgColor     = tsl::Color(0x5, 0x4, 0x1, 0xC);
                borderColor = tsl::Color(0xF, 0xB, 0x2, 0xF);
                titleColor  = tsl::Color(0xF, 0xC, 0x3, 0xF);
                headline    = "Status file not found";
                subtitle    = "Run switch_updater.ps1 -Mode Check";
            }

            const s32 pad = 4;
            const s32 bx = x + pad;
            const s32 by = y + pad;
            const s32 bw = w - pad * 2;
            const s32 bh = h - pad * 2;

            renderer->drawRect(bx, by, bw, bh, renderer->a(bgColor));
            // Border (2px)
            renderer->drawRect(bx, by, bw, 2, renderer->a(borderColor));
            renderer->drawRect(bx, by + bh - 2, bw, 2, renderer->a(borderColor));
            renderer->drawRect(bx, by, 2, bh, renderer->a(borderColor));
            renderer->drawRect(bx + bw - 2, by, 2, bh, renderer->a(borderColor));

            renderer->drawString(headline, false, bx + 14, by + 32, 22, renderer->a(titleColor));
            renderer->drawString(subtitle, false, bx + 14, by + 58, 16, renderer->a(tsl::Color(0xD, 0xD, 0xD, 0xF)));
        }), 82);

        // If updates are pending, list every item= line clearly
        if (m_status.state == updater::OverallState::UpdateNeeded && !m_status.items.empty()) {
            list->addItem(new tsl::elm::CategoryHeader("Pending Updates"));
            for (const auto& item : m_status.items) {
                auto wrapped = updater::wrapText(item, 36);
                const s32 rowH = static_cast<s32>(16 + wrapped.size() * 20);
                list->addItem(new tsl::elm::CustomDrawer([wrapped](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                    s32 cy = y + 20;
                    for (size_t i = 0; i < wrapped.size(); ++i) {
                        std::string prefix = (i == 0) ? "\xE2\x80\xA2 " : "  ";
                        renderer->drawString(prefix + wrapped[i], false, x + 8, cy, 16, renderer->a(tsl::Color(0xF, 0xB, 0xB, 0xF)));
                        cy += 20;
                    }
                }), rowH);
            }
        }

        // Status details
        list->addItem(new tsl::elm::CategoryHeader("Status Details"));

        m_lastCheckedItem = new tsl::elm::ListItem("Last checked", m_status.lastChecked);
        list->addItem(m_lastCheckedItem);

        m_wifiLinkItem = new tsl::elm::ListItem("Wi-Fi Link", linkLabel(m_status));
        list->addItem(m_wifiLinkItem);

        m_lastPingedItem = new tsl::elm::ListItem("Last pinged", m_status.lastPinged);
        list->addItem(m_lastPingedItem);

        m_heartbeatItem = new tsl::elm::ListItem("Smash Heartbeat", m_heartbeat.summary);
        list->addItem(m_heartbeatItem);

        // Wi-Fi troubleshooting line (only when OFFLINE / STALE / UNKNOWN / status file missing)
        {
            const std::string hint = troubleshootHint(m_status);
            if (!hint.empty()) {
                const bool stale = (m_status.state != updater::OverallState::Missing &&
                                    m_status.linkState == updater::LinkState::Stale);
                auto wrapped = updater::wrapText(hint, 40);
                const s32 rowH = static_cast<s32>(14 + wrapped.size() * 19);
                list->addItem(new tsl::elm::CustomDrawer([wrapped, stale](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                    const tsl::Color bg     = stale ? tsl::Color(0x5, 0x4, 0x1, 0xC) : tsl::Color(0x5, 0x1, 0x1, 0xC);
                    const tsl::Color border = stale ? tsl::Color(0xF, 0xB, 0x2, 0xF) : tsl::Color(0xF, 0x3, 0x3, 0xF);
                    const tsl::Color text   = stale ? tsl::Color(0xF, 0xD, 0x8, 0xF) : tsl::Color(0xF, 0xA, 0xA, 0xF);
                    const s32 bx = x + 4, by = y + 3, bw = w - 8, bh = h - 6;
                    renderer->drawRect(bx, by, bw, bh, renderer->a(bg));
                    renderer->drawRect(bx, by, 3, bh, renderer->a(border));
                    s32 cy = y + 22;
                    for (const auto& line : wrapped) {
                        renderer->drawString(line, false, bx + 10, cy, 15, renderer->a(text));
                        cy += 19;
                    }
                }), rowH);
            }
        }

        // Actions
        list->addItem(new tsl::elm::CategoryHeader("Actions"));

        auto* refreshItem = new tsl::elm::ListItem("Refresh Status", "Re-read SD");
        m_refreshItem = refreshItem;
        refreshItem->setClickListener([](u64 keys) {
            // D-Pad-only: A never confirms. Touch taps still work.
            if (keys & KEY_A) {
                return false;  // A never confirms (D-Pad Right hold activates the item)
            }
            if (false) {
                tsl::swapTo<SwitchUpdaterGui>();
                return true;
            }
            return false;
        });
        list->addItem(refreshItem);

        // Request PC Check: ask the PC app to run Check for Updates (flag file on SD)
        const bool requestPending = checkRequestPending();
        auto* requestItem = new tsl::elm::ListItem("Request PC Check", requestPending ? "Waiting for PC" : "");
        m_requestItem = requestItem;
        requestItem->setClickListener([](u64 keys) {
            // D-Pad-only: A never confirms. Touch taps still work.
            if (keys & KEY_A) {
                return false;  // A never confirms (D-Pad Right hold activates the item)
            }
            if (false) {
                writeCheckRequest();
                tsl::swapTo<SwitchUpdaterGui>();
                return true;
            }
            return false;
        });
        list->addItem(requestItem);
        if (requestPending) {
            list->addItem(new tsl::elm::CustomDrawer([](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                renderer->drawString("Check requested â waiting for PC app...",
                                     false, x + 12, y + 20, 15, renderer->a(tsl::Color(0xF, 0xC, 0x3, 0xF)));
            }), 28);
        }

        // Daybreak firmware reminder: staged firmware found in sdmc:/firmware/<folder>/
        const std::vector<std::string> stagedFw = findStagedFirmware();
        if (!stagedFw.empty()) {
            const std::string stagedFolder = stagedFw.back();
            list->addItem(new tsl::elm::CustomDrawer([stagedFolder](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                renderer->drawRect(x + 4, y + 2, w - 8, h - 4, renderer->a(tsl::Color(0x5, 0x4, 0x1, 0xC)));
                renderer->drawString((stagedFolder.empty() ? std::string("Firmware staged: /firmware/") : "Firmware staged: /firmware/" + stagedFolder + "/").c_str(),
                                     false, x + 12, y + 22, 17, renderer->a(tsl::Color(0xF, 0xC, 0x3, 0xF)));
                renderer->drawString("Install via Album -> Daybreak -> Install -> Preserve settings",
                                     false, x + 12, y + 44, 15, renderer->a(tsl::Color(0xF, 0xF, 0xF, 0xF)));
            }), 54);
        }

        // Hint footer
        list->addItem(new tsl::elm::CustomDrawer([](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
            renderer->drawString("D-Pad only: Up/Down move | Hold Right select | Hold Left back",
                                 false, x + 8, y + 22, 14, renderer->a(tsl::Color(0x9, 0x9, 0x9, 0xF)));
        }), 34);

        if (stagedFw.empty()) {
            list->addItem(new tsl::elm::CustomDrawer([](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                renderer->drawString("FW updates: Stage in PC app, then install via Album -> Daybreak",
                                     false, x + 8, y + 18, 14, renderer->a(tsl::Color(0x9, 0x9, 0x9, 0xF)));
            }), 26);
        }

        frame->setContent(list);
        return frame;
    }

    // Fire the focused action after a completed D-Pad Right hold.
    void activateFocused() {
        tsl::elm::Element* f = this->getFocusedElement();
        const u64 now = armTicksToNs(armGetSystemTick());
        if (f != nullptr && f == m_requestItem) {
            const bool ok = writeCheckRequest();
            g_hold.confirm = ok ? "Check requested" : "Could not write request";
            g_hold.confirmUntilNs = now + kDpadConfirmNs;
            tsl::swapTo<SwitchUpdaterGui>();
        } else if (f != nullptr && f == m_refreshItem) {
            g_hold.confirm = "Status refreshed";
            g_hold.confirmUntilNs = now + kDpadConfirmNs;
            tsl::swapTo<SwitchUpdaterGui>();
        } else {
            g_hold.confirm = "Nothing to select here";
            g_hold.confirmUntilNs = now + kDpadConfirmNs;
        }
    }

    virtual bool handleInput(u64 keysDown, u64 keysHeld, const HidTouchState &touchPos,
                             HidAnalogStickState joyStickPosLeft, HidAnalogStickState joyStickPosRight) override {
        (void)touchPos; (void)joyStickPosLeft; (void)joyStickPosRight;
        constexpr u64 kFace = HidNpadButton_A | HidNpadButton_B | HidNpadButton_X | HidNpadButton_Y;
        // A/B/X/Y are swallowed: never confirmation / back buttons.
        if ((keysDown | keysHeld) & kFace) {
            resetHold();
            return true;
        }
        const bool right = (keysHeld & HidNpadButton_Right) != 0;
        const bool left  = (keysHeld & HidNpadButton_Left) != 0;
        const bool updown = ((keysHeld & (HidNpadButton_Up | HidNpadButton_Down)) != 0);
        const u64 others = keysHeld & ~(HidNpadButton_Right | HidNpadButton_Left) & 0xFFFF;
        const u64 now = armTicksToNs(armGetSystemTick());

        DpadHoldDir dir = DpadHoldDir::None;
        if (right && !left && !updown && others == 0) dir = DpadHoldDir::Right;
        else if (left && !right && !updown && others == 0) dir = DpadHoldDir::Left;

        if (dir == DpadHoldDir::None) {
            resetHold();
            // Let Up/Down (and anything else not a face button) reach default navigation.
            (void)keysDown;
            return false;
        }
        if (g_hold.dir != dir) {
            g_hold.dir = dir;
            g_hold.startNs = now;
            g_hold.fired = false;
            g_hold.progress = 0.0f;
        }
        if (!g_hold.fired) {
            const u64 elapsed = now - g_hold.startNs;
            g_hold.progress = elapsed >= kDpadHoldNs ? 1.0f : static_cast<float>(elapsed) / static_cast<float>(kDpadHoldNs);
            if (elapsed >= kDpadHoldNs) {
                g_hold.fired = true;  // must release before it can fire again
                g_hold.progress = 1.0f;
                if (dir == DpadHoldDir::Right) {
                    activateFocused();  // may swap the GUI: do nothing afterwards
                    return true;
                } else {
                    g_hold.confirm.clear();
                    tsl::goBack();      // single GUI: closes the overlay
                    return true;
                }
            }
        }
        return true;  // consume Left/Right so focus never moves sideways
    }

    virtual void update() override {
        if (g_requestRefresh.exchange(false, std::memory_order_acq_rel)) {
            tsl::swapTo<SwitchUpdaterGui>();
            return;
        }
        // Lightweight auto-refresh every 3 seconds
        const u64 nowTick = armGetSystemTick();
        const u64 elapsedNs = armTicksToNs(nowTick - m_lastAutoRefreshTick);
        if (elapsedNs >= 3'000'000'000ULL) {
            auto prevState = m_status.state;
            auto prevCount = m_status.items.size();
            auto prevHint = troubleshootHint(m_status);
            reloadData();
            if (m_status.state != prevState || m_status.items.size() != prevCount ||
                troubleshootHint(m_status) != prevHint) {
                tsl::swapTo<SwitchUpdaterGui>();
            } else {
                updateDynamicValues();
            }
        }
    }
};

class SwitchUpdaterOverlay : public tsl::Overlay {
public:
    virtual void initServices() override {
        ult::useStickNavigation = false;   // D-Pad only: analog sticks never navigate
        tsl::overrideBackButton = true;    // B never goes back / closes; D-Pad Left hold does
    }
    virtual void exitServices() override {}

    virtual void onShow() override {
        writeConsoleInfo();
        g_requestRefresh.store(true, std::memory_order_release);
        resetHold();
    }

    virtual void onHide() override {}

    virtual std::unique_ptr<tsl::Gui> loadInitialGui() override {
        writeConsoleInfo();  // also covers the very first open
        return initially<SwitchUpdaterGui>();
    }
};

} // namespace

int main(int argc, char** argv) {
    return tsl::loop<SwitchUpdaterOverlay>(argc, argv);
}
