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
#include <cstring>
#include <cstdlib>
#include <malloc.h>

namespace {

// Guaranteed embedded version marker for desktop binary version detection (sources_catalog.json).
static const char* const kOverlayVersion = "v1.5.13";
static const char* const kOverlayVersionMarker = "SwitchUpdater v1.5.13";

static std::atomic<bool> g_requestRefresh{false};
static bool g_nifmOk = false;

// 0 = Switch Mods tab, 1 = Smash Mods tab (toggled with D-Pad Left / Right tap).
static int g_activeTab = 0;

// v1.4.15: safety badge color helper
static tsl::Color safetyColor(const std::string& level) {
    if (level == "safe") return tsl::Color(0x4, 0xF, 0x6, 0xF);
    if (level == "caution") return tsl::Color(0xF, 0xC, 0x3, 0xF);
    if (level == "unsafe" || level == "high") return tsl::Color(0xF, 0x4, 0x4, 0xF);
    return tsl::Color(0x9, 0xA, 0xB, 0xF);
}

static int64_t currentSwitchUnixTime() {
    u64 ts = 0;
    if (R_SUCCEEDED(timeGetCurrentTime(TimeType_UserSystemClock, &ts)) && ts > 0) {
        return static_cast<int64_t>(ts);
    }
    return static_cast<int64_t>(std::time(nullptr));
}

// Purely local OS query (zero network traffic): reads Switch LAN IP via nifm and
// ftpsrv port from sdmc:/config/ftpsrv/config.ini (fallback 5000). Never reads password.
static std::string readLiveFtpHeader() {
    const int port = updater::readFtpsrvPort();
    u32 ip = 0;
    if (g_nifmOk && R_SUCCEEDED(nifmGetCurrentIpAddress(&ip)) && ip != 0) {
        char buf[64];
        std::snprintf(buf, sizeof(buf), "FTP: %u.%u.%u.%u:%d",
                      static_cast<unsigned>(ip & 0xFFu),
                      static_cast<unsigned>((ip >> 8) & 0xFFu),
                      static_cast<unsigned>((ip >> 16) & 0xFFu),
                      static_cast<unsigned>((ip >> 24) & 0xFFu),
                      port);
        return buf;
    }
    char buf[64];
    std::snprintf(buf, sizeof(buf), "FTP: offline (port %d)", port);
    return buf;
}

static std::string troubleshootHint(const updater::UpdaterStatus& st) {
    static const char* kNotConnected =
        "Not connected \xE2\x80\x94 make sure your PC and Switch are on the same Wi-Fi (or hotspot) and ftpsrv is running.";
    static const char* kStale =
        "Link is stale \xE2\x80\x94 reconnect your PC and Switch to the same Wi-Fi and run a check.";
    if (st.state == updater::OverallState::Missing) {
        return kNotConnected;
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
// Console info writer (local SD card only - zero network calls).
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

    mkdir("sdmc:/ultimate", 0777);
    mkdir("sdmc:/ultimate/autoupdater", 0777);

    const int64_t now = currentSwitchUnixTime();
    char stamp[32] = "unknown";
    const std::time_t t = static_cast<std::time_t>(now);
    std::tm tmv = {};
    if (localtime_r(&t, &tmv) != nullptr) {
        std::strftime(stamp, sizeof(stamp), "%Y-%m-%d %H:%M:%S", &tmv);
    }

    FILE* f = std::fopen("sdmc:/ultimate/autoupdater/console_info.txt", "w");
    if (f == nullptr) return;
    std::fprintf(f, "hos_version=%s\nams_version=%s\ntimestamp=%s\nunix_time=%lld\nwritten_by=%s\n",
                 hos.c_str(), ams.c_str(), stamp, static_cast<long long>(now), kOverlayVersionMarker);
    std::fclose(f);
}

// ---------------------------------------------------------------------------
// Daybreak firmware reminder: scan sdmc:/firmware/ for staged .nca files.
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
    if (out.empty() && dirHasNca("sdmc:/firmware/")) out.push_back("");
    std::sort(out.begin(), out.end());
    return out;
}

// ---------------------------------------------------------------------------
// "Request PC Check": writes local flag file sdmc:/ultimate/autoupdater/check_request.txt.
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
    std::fprintf(f, "requested\ntimestamp=%s\nunix_time=%lld\nrequested_by=%s\n",
                 stamp, static_cast<long long>(now), kOverlayVersionMarker);
    std::fclose(f);
    return true;
}

// ---------------------------------------------------------------------------
// Reboot to Hekate Tools (USB SD Card mode) - 100% local, zero network calls.
// Loads a Hekate payload from the SD card, patches CTCaer's official Hekate
// Payload Storage header (boot_cfg_t at offset 0x94) in memory so Nyx opens
// straight into USB Tools -> SD Card, hands it to Atmosphère's bpc:ams
// SetRebootPayload (cmd 65001) and reboots via spsm.
// ---------------------------------------------------------------------------
static constexpr size_t kIramPayloadMaxSize = 0x24000;  // IRAM_PAYLOAD_MAX_SIZE
static constexpr size_t kHekateBootCfgOff   = 0x94;

static const char* const kHekatePayloadCandidates[] = {
    "sdmc:/bootloader/update.bin",
    "sdmc:/payload.bin",
    "sdmc:/atmosphere/reboot_payload.bin",
};
static const char* kNyxPath = "sdmc:/bootloader/sys/nyx.bin";

static bool localFileExists(const char* path) {
    struct stat st = {};
    return stat(path, &st) == 0 && S_ISREG(st.st_mode);
}

static bool nyxPresent() { return localFileExists(kNyxPath); }

static std::string findHekatePayload() {
    for (const char* p : kHekatePayloadCandidates) {
        if (localFileExists(p)) return p;
    }
    return "";
}

static std::string resultHex(Result rc) {
    char buf[16];
    std::snprintf(buf, sizeof(buf), "0x%X", static_cast<unsigned>(rc));
    return buf;
}

// Connect to Atmosphère's bpc:ams named port ("ams:bpc" tried as a fallback name).
static Result connectAmsBpc(Service* out) {
    Handle h = INVALID_HANDLE;
    Result rc = svcConnectToNamedPort(&h, "bpc:ams");
    if (R_FAILED(rc)) {
        Handle h2 = INVALID_HANDLE;
        const Result rc2 = svcConnectToNamedPort(&h2, "ams:bpc");
        if (R_SUCCEEDED(rc2)) { h = h2; rc = rc2; }
    }
    if (R_SUCCEEDED(rc)) serviceCreate(out, h);
    return rc;
}

struct HekateRebootResult {
    bool ok = false;
    std::string message;
};

static HekateRebootResult rebootToHekateTools() {
    HekateRebootResult res;
    const std::string path = findHekatePayload();
    if (path.empty()) {
        res.message = "No Hekate payload found (bootloader/update.bin, payload.bin, atmosphere/reboot_payload.bin)";
        return res;
    }

    FILE* f = std::fopen(path.c_str(), "rb");
    if (f == nullptr) {
        res.message = "Could not open " + path;
        return res;
    }
    std::fseek(f, 0, SEEK_END);
    const long sz = std::ftell(f);
    std::fseek(f, 0, SEEK_SET);
    if (sz <= static_cast<long>(kHekateBootCfgOff + 4) || sz > static_cast<long>(kIramPayloadMaxSize)) {
        std::fclose(f);
        res.message = "Invalid Hekate payload size in " + path;
        return res;
    }

    // Page-aligned, zero-padded buffer (HIPC map-alias friendly).
    void* raw = memalign(0x1000, kIramPayloadMaxSize);
    if (raw == nullptr) {
        std::fclose(f);
        res.message = "Out of memory loading Hekate payload";
        return res;
    }
    std::memset(raw, 0, kIramPayloadMaxSize);
    u8* payload = static_cast<u8*>(raw);
    const size_t got = std::fread(payload, 1, static_cast<size_t>(sz), f);
    std::fclose(f);
    if (got != static_cast<size_t>(sz)) {
        std::free(raw);
        res.message = "Could not read " + path;
        return res;
    }

    const bool nyx = nyxPresent();
    if (nyx) {
        payload[0x94] = 0x01;  // boot_cfg: BOOT_CFG_AUTOBOOT_EN
        payload[0x95] = 0x00;  // autoboot = 0 (force Nyx menu)
        payload[0x96] = 0x00;  // autoboot_list = 0
        payload[0x97] = 0x20;  // extra_cfg: EXTRA_CFG_NYX_UMS (Run UMS)
        payload[0x98] = 0x00;  // ums: NYX_UMS_SD_CARD
    }

    Service bpc = {};
    Result rc = connectAmsBpc(&bpc);
    if (R_FAILED(rc)) {
        std::free(raw);
        res.message = "Atmosphère bpc:ams not available (" + resultHex(rc) + ")";
        return res;
    }
    rc = serviceDispatch(&bpc, 65001,
        .buffer_attrs = { SfBufferAttr_In | SfBufferAttr_HipcMapAlias },
        .buffers = { { payload, kIramPayloadMaxSize } },
    );
    serviceClose(&bpc);
    std::free(raw);
    if (R_FAILED(rc)) {
        res.message = "Setting reboot payload failed (" + resultHex(rc) + ")";
        return res;
    }

    rc = spsmInitialize();
    if (R_FAILED(rc)) {
        res.message = "spsm unavailable (" + resultHex(rc) + ")";
        return res;
    }
    rc = spsmShutdown(true);
    spsmExit();
    if (R_FAILED(rc)) {
        res.message = "Reboot request failed (" + resultHex(rc) + ")";
        return res;
    }
    res.ok = true;
    res.message = nyx ? "Rebooting to Hekate USB Tools (SD Card)..."
                      : "nyx.bin missing - rebooting to Hekate menu...";
    return res;
}

// Update-detected prompt bookkeeping (per overlay session / status signature).
static std::string g_hekatePromptDismissedSig;
static bool g_hekatePromptShownOnce = false;
static bool g_hekateConfirmFromPrompt = false;
static std::string g_hekateConfirmSig;
static std::string g_hekateConfirmError;
static bool g_overlayShownAgain = false;


// ---------------------------------------------------------------------------
// v1.5.13: Home Menu safety gate + non-core mod install request (100% local SD, zero network).
// ---------------------------------------------------------------------------
struct HomeMenuCheck {
    bool onHomeMenu = false;
    bool serviceError = false;
    u64 runningPid = 0;
    std::string reason;
};

static HomeMenuCheck checkHomeMenuStatus() {
    HomeMenuCheck out;
    Result rc = pmdmntInitialize();
    if (R_FAILED(rc)) {
        out.serviceError = true;
        out.reason = "Close game (Home Menu only) to install mods";
        return out;
    }
    u64 pid = 0;
    rc = pmdmntGetApplicationProcessId(&pid);
    pmdmntExit();
    if (R_SUCCEEDED(rc) && pid != 0) {
        out.runningPid = pid;
        out.reason = "Close game (Home Menu only) to install mods";
        return out;
    }
    // Horizon pm:dmnt returns Module 15 (PM), Description 1 (0x20F) when no application is running.
    if (R_FAILED(rc) && R_MODULE(rc) == 15 && R_DESCRIPTION(rc) == 1) {
        out.onHomeMenu = true;
        return out;
    }
    out.serviceError = true;
    out.reason = "Close game (Home Menu only) to install mods";
    return out;
}

static bool installRequestPending() {
    struct stat st = {};
    return stat(updater::INSTALL_REQUEST_PATH, &st) == 0;
}

static bool writeInstallRequest(const std::vector<std::string>& items, std::string* outReqId = nullptr) {
    mkdir("sdmc:/ultimate", 0777);
    mkdir("sdmc:/ultimate/autoupdater", 0777);
    const int64_t ts = currentSwitchUnixTime();
    const u32 tickLow = static_cast<u32>(armGetSystemTick() & 0xFFFFu);
    char reqBuf[64];
    std::snprintf(reqBuf, sizeof(reqBuf), "%lld_%04x", static_cast<long long>(ts), static_cast<unsigned>(tickLow));
    const std::string reqId(reqBuf);
    if (outReqId != nullptr) *outReqId = reqId;

    std::string itemsCsv;
    for (size_t i = 0; i < items.size(); ++i) {
        if (i > 0) itemsCsv += ",";
        itemsCsv += items[i];
    }

    FILE* f = std::fopen(updater::INSTALL_REQUEST_PATH, "wb");
    if (f == nullptr) return false;
    std::fprintf(f,
                 "version=1\n"
                 "request_id=%s\n"
                 "timestamp=%lld\n"
                 "mode=non_core_only\n"
                 "home_menu_verified=1\n"
                 "scope=all_non_core\n"
                 "items=%s\n"
                 "source=%s\n",
                 reqId.c_str(),
                 static_cast<long long>(ts),
                 itemsCsv.c_str(),
                 kOverlayVersionMarker);
    std::fclose(f);

    // Initialize install_status.txt so the overlay immediately shows waiting feedback.
    FILE* sf = std::fopen(updater::INSTALL_STATUS_PATH, "wb");
    if (sf != nullptr) {
        std::fprintf(sf,
                     "state=pending\n"
                     "request_id=%s\n"
                     "completed=0\n"
                     "total=%zu\n"
                     "percent=0\n"
                     "message=Waiting for PC app over Wi-Fi FTP...\n",
                     reqId.c_str(),
                     items.size());
        std::fclose(sf);
    }
    return true;
}

static std::vector<std::string> g_pendingNonCoreItems;
static std::vector<std::string> g_pendingCoreItems;
static std::string g_installConfirmError;
static bool g_hekatePromptHasNonCore = false;

// ---------------------------------------------------------------------------
// D-Pad-only controls (v1.4.0):
//   D-Pad Up / Down         : move selection
//   Tap D-Pad Left / Right  : switch tabs (Switch Mods <-> Smash Mods)
//   Hold D-Pad Right (0.6s) : activate focused action (Refresh / Request PC Check)
//   Hold D-Pad Left  (0.6s) : back / close overlay
//   A, B, X, Y and analog sticks are never used.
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

class DpadOverlayFrame : public tsl::elm::OverlayFrame {
public:
    DpadOverlayFrame(const std::string& title, const std::string& subtitle)
        : tsl::elm::OverlayFrame(title, subtitle) {}

    virtual void draw(tsl::gfx::Renderer* renderer) override {
        tsl::elm::OverlayFrame::draw(renderer);
        const s32 fbH = tsl::cfg::FramebufferHeight;
        const s32 fbW = tsl::cfg::FramebufferWidth;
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
            std::string label = right ? "Hold Right (Select) " : "Hold Left (Back) ";
            label += holdBar(g_hold.progress);
            char pct[48];
            if (g_hold.fired) {
                if (!g_hold.confirm.empty() && now < g_hold.confirmUntilNs)
                    std::snprintf(pct, sizeof(pct), "  %s", g_hold.confirm.c_str());
                else
                    std::snprintf(pct, sizeof(pct), "  release");
            } else {
                const float left = 0.6f * (1.0f - g_hold.progress);
                std::snprintf(pct, sizeof(pct), " %3d%%  %.1fs",
                              static_cast<int>(g_hold.progress * 100.0f + 0.5f), left);
            }
            label += pct;
            renderer->drawString(label, false, x, fbH - 40, 18,
                                 renderer->a(g_hold.fired ? okCol : warnCol));
            const s32 bx = x, by = fbH - 28, bw = fbW - 2 * x - 20, bh = 8;
            renderer->drawRect(bx, by, bw, bh, renderer->a(trackCol));
            const s32 fw = static_cast<s32>(bw * g_hold.progress);
            if (fw > 0) renderer->drawRect(bx, by, fw, bh, renderer->a(g_hold.fired ? okCol : fillCol));
        } else if (!g_hold.confirm.empty() && now < g_hold.confirmUntilNs) {
            renderer->drawString(g_hold.confirm, false, x, fbH - 36, 19, renderer->a(okCol));
        } else {
            renderer->drawString("D-Pad: Tap L/R Tab | Hold R Select | Hold L Back",
                                 false, x - 6, fbH - 36, 16, renderer->a(textCol));
        }
    }
};

struct UnsafeWarningItem {
    std::string name;
    std::string label;
    std::string reason;
};

static std::vector<UnsafeWarningItem> g_pendingUnsafeWarnings;

class SwitchUpdaterGui;
class HekateRebootConfirmGui;
class InstallNonCoreConfirmGui;

// v1.4.15: Explicit on-console Wi-Fi / Online Safety Warning confirmation (100% D-Pad only).
class SafetyConfirmGui : public tsl::Gui {
public:
    virtual tsl::elm::Element* createUI() override {
        auto* frame = new DpadOverlayFrame("Wi-Fi / Online Safety Warning", kOverlayVersion);
        auto* list = new tsl::elm::List();

        list->addItem(new tsl::elm::CustomDrawer([](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
            const s32 bx = x + 4, by = y + 4, bw = w - 8, bh = h - 8;
            renderer->drawRect(bx, by, bw, bh, renderer->a(tsl::Color(0x5, 0x1, 0x1, 0xE)));
            renderer->drawRect(bx, by, bw, 2, renderer->a(tsl::Color(0xF, 0x3, 0x3, 0xF)));
            renderer->drawRect(bx, by + bh - 2, bw, 2, renderer->a(tsl::Color(0xF, 0x3, 0x3, 0xF)));
            renderer->drawString("UNSAFE / HIGH-RISK UPDATES", false, bx + 12, by + 28, 19, renderer->a(tsl::Color(0xF, 0x4, 0x4, 0xF)));
            renderer->drawString("Review before requesting PC update", false, bx + 12, by + 52, 15, renderer->a(tsl::Color(0xE, 0xE, 0xE, 0xF)));
        }), 74);

        list->addItem(new tsl::elm::CategoryHeader("Flagged Pending Items"));
        for (const auto& u : g_pendingUnsafeWarnings) {
            std::string line = u.name + " [" + (u.label.empty() ? "Wi-Fi Unsafe" : u.label) + "]";
            if (!u.reason.empty()) line += " - " + u.reason;
            auto wrapped = updater::wrapText(line, 36);
            const s32 rowH = static_cast<s32>(14 + wrapped.size() * 19);
            list->addItem(new tsl::elm::CustomDrawer([wrapped](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                s32 cy = y + 20;
                for (const auto& l : wrapped) {
                    renderer->drawString(l, false, x + 8, cy, 15, renderer->a(tsl::Color(0xF, 0x9, 0x9, 0xF)));
                    cy += 19;
                }
            }), rowH);
        }

        list->addItem(new tsl::elm::CustomDrawer([](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
            renderer->drawString("Hold D-Pad RIGHT (0.6s): Confirm & Request", false, x + 8, y + 22, 15, renderer->a(tsl::Color(0xF, 0xC, 0x3, 0xF)));
            renderer->drawString("Hold D-Pad LEFT  (0.6s): Cancel & Go Back", false, x + 8, y + 44, 15, renderer->a(tsl::Color(0x4, 0xF, 0x6, 0xF)));
        }), 60);

        frame->setContent(list);
        return frame;
    }

    virtual bool handleInput(u64 keysDown, u64 keysHeld, const HidTouchState &touchPos,
                             HidAnalogStickState joyStickPosLeft, HidAnalogStickState joyStickPosRight) override;
};

class SwitchUpdaterGui : public tsl::Gui {
private:
    updater::UpdaterStatus m_status;
    updater::RichStatus m_rich;
    updater::HeartbeatStatus m_heartbeat;
    updater::InstallStatus m_installStatus;
    HomeMenuCheck m_homeMenu;
    std::string m_ftpHeader;
    uint64_t m_lastHbCounter = 0;
    bool m_hasLastHbCounter = false;
    u64 m_lastAutoRefreshTick = 0;

    tsl::elm::ListItem* m_lastCheckedItem = nullptr;
    tsl::elm::ListItem* m_wifiLinkItem = nullptr;
    tsl::elm::ListItem* m_lastPingedItem = nullptr;
    tsl::elm::ListItem* m_heartbeatItem = nullptr;
    tsl::elm::ListItem* m_refreshItem = nullptr;
    tsl::elm::ListItem* m_requestItem = nullptr;
    tsl::elm::ListItem* m_installNonCoreItem = nullptr;
    tsl::elm::ListItem* m_hekateItem = nullptr;
    bool m_promptChecked = false;

    void reloadData() {
        m_status = updater::readUpdaterStatus();
        m_rich = updater::readRichStatus();
        m_installStatus = updater::readInstallStatus();
        m_homeMenu = checkHomeMenuStatus();
        m_ftpHeader = readLiveFtpHeader();
        m_heartbeat = updater::readHeartbeatStatus(
            m_lastHbCounter, m_hasLastHbCounter, currentSwitchUnixTime());
        if (m_heartbeat.present) {
            m_lastHbCounter = m_heartbeat.counter;
            m_hasLastHbCounter = true;
        }
        m_lastAutoRefreshTick = armGetSystemTick();
    }

    void updateDynamicValues() {
        if (m_lastCheckedItem) m_lastCheckedItem->setValue(
            !m_rich.lastChecked.empty() ? m_rich.lastChecked : m_status.lastChecked);
        if (m_wifiLinkItem)    m_wifiLinkItem->setValue(linkLabel(m_status));
        if (m_lastPingedItem)  m_lastPingedItem->setValue(m_status.lastPinged);
        if (m_heartbeatItem)   m_heartbeatItem->setValue(m_heartbeat.summary);
    }

    std::vector<std::string> switchPendingList() const {
        if (m_rich.present) return m_rich.switchUpdates;
        return m_status.items;
    }

    // Signature of the currently detected updates (update_status.txt items + status.json lists).
    std::string updateSignature() const {
        std::string sig = std::to_string(static_cast<int>(m_status.state));
        for (const auto& i : m_status.items) sig += "|T:" + i;
        for (const auto& i : m_rich.switchUpdates) sig += "|S:" + i;
        for (const auto& e : m_rich.smashUpdates) sig += "|M:" + e.name + ":" + e.latest;
        return sig;
    }

    size_t availableUpdateCount() const {
        size_t n = switchPendingList().size();
        n += m_rich.smashUpdates.size();
        if (m_status.state == updater::OverallState::UpdateNeeded && n == 0) n = 1;
        return n;
    }


    void collectNonCoreAndCore(std::vector<std::string>& nonCore, std::vector<std::string>& core) const {
        nonCore.clear();
        core.clear();
        auto addUnique = [](std::vector<std::string>& vec, const std::string& val) {
            if (val.empty()) return;
            for (const auto& x : vec) if (x == val) return;
            vec.push_back(val);
        };
        if (m_rich.present) {
            for (const auto& e : m_rich.smashUpdates) {
                addUnique(nonCore, e.name);
            }
            if (!m_rich.switchUpdateEntries.empty()) {
                for (const auto& e : m_rich.switchUpdateEntries) {
                    if (updater::isCoreUpdateItem(e.name, e.updateType)) addUnique(core, e.name);
                    else addUnique(nonCore, e.name);
                }
            } else {
                for (const auto& s : m_rich.switchUpdates) {
                    if (updater::isCoreUpdateItem(s)) addUnique(core, s);
                    else addUnique(nonCore, s);
                }
            }
        } else {
            for (const auto& s : m_status.items) {
                if (updater::isCoreUpdateItem(s)) addUnique(core, s);
                else addUnique(nonCore, s);
            }
        }
    }

    // Auto prompt: pop up when updates are detected; never again for the same
    // status after it was dismissed (until the detected update set changes).
    bool maybeShowHekatePrompt() {
        if (m_installStatus.isActive() || m_installStatus.isPending()) return false;
        if (availableUpdateCount() == 0) return false;
        const std::string sig = updateSignature();
        if (sig == g_hekatePromptDismissedSig) return false;
        std::vector<std::string> nonCore, core;
        collectNonCoreAndCore(nonCore, core);
        g_hekatePromptHasNonCore = !nonCore.empty() && m_homeMenu.onHomeMenu;
        g_hekateConfirmFromPrompt = true;
        g_hekateConfirmSig = sig;
        g_hekateConfirmError.clear();
        resetHold();
        tsl::changeTo<HekateRebootConfirmGui>();
        return true;
    }

public:
    SwitchUpdaterGui() {
        reloadData();
    }

    virtual tsl::elm::Element* createUI() override {
        std::string sub = std::string(kOverlayVersion) +
                          (g_consoleInfoSummary.empty() ? "" : ("  " + g_consoleInfoSummary));
        auto* frame = new DpadOverlayFrame("Switch Auto-Updater", sub);
        auto* list = new tsl::elm::List();

        // Top bar: Live FTP IP:port + Switch Mods / Smash Mods tab indicator
        list->addItem(new tsl::elm::CustomDrawer([this](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
            const s32 bx = x + 4, by = y + 2, bw = w - 8;
            const bool isSmash = (g_activeTab == 1);
            const tsl::Color ftpCol = (m_ftpHeader.find("offline") == std::string::npos)
                ? tsl::Color(0x4, 0xE, 0xF, 0xF)
                : tsl::Color(0xF, 0xB, 0x3, 0xF);
            renderer->drawRect(bx, by, bw, 28, renderer->a(tsl::Color(0x1, 0x2, 0x3, 0xD)));
            renderer->drawString(m_ftpHeader, false, bx + 10, by + 20, 16, renderer->a(ftpCol));

            // Tab pills
            const s32 ty = by + 34, th = 30, half = (bw - 6) / 2;
            const tsl::Color activeBg = tsl::Color(0x2, 0x5, 0x9, 0xE);
            const tsl::Color activeBd = tsl::Color(0x4, 0xD, 0xF, 0xF);
            const tsl::Color idleBg   = tsl::Color(0x2, 0x2, 0x3, 0xB);
            const tsl::Color activeTx = tsl::Color(0xF, 0xF, 0xF, 0xF);
            const tsl::Color idleTx   = tsl::Color(0x9, 0x9, 0xA, 0xF);

            renderer->drawRect(bx, ty, half, th, renderer->a(!isSmash ? activeBg : idleBg));
            if (!isSmash) renderer->drawRect(bx, ty + th - 2, half, 2, renderer->a(activeBd));
            renderer->drawString(!isSmash ? "[Switch Mods]" : "Switch Mods", false, bx + 16, ty + 21, 16,
                                 renderer->a(!isSmash ? activeTx : idleTx));

            const s32 rx = bx + half + 6;
            renderer->drawRect(rx, ty, half, th, renderer->a(isSmash ? activeBg : idleBg));
            if (isSmash) renderer->drawRect(rx, ty + th - 2, half, 2, renderer->a(activeBd));
            renderer->drawString(isSmash ? "[Smash Mods]" : "Smash Mods", false, rx + 20, ty + 21, 16,
                                 renderer->a(isSmash ? activeTx : idleTx));
        }), 70);

        // v1.5.13: Live non-core install progress + Do-Not-Sleep banner (from install_status.txt).
        if (m_installStatus.isActive()) {
            const auto ist = m_installStatus;
            const std::string itemLine = ist.currentItem.empty()
                ? (ist.message.empty() ? "Transferring non-core mods over Wi-Fi FTP..." : ist.message)
                : ("Installing: " + ist.currentItem);
            int pct = ist.percent;
            if (pct < 0 && ist.total > 0) pct = (ist.completed * 100) / ist.total;
            if (pct < 0) pct = 0;
            if (pct > 100) pct = 100;
            char progBuf[96];
            if (ist.total > 0) {
                std::snprintf(progBuf, sizeof(progBuf), "%d / %d (%d%%)%s%s",
                              ist.completed, ist.total, pct,
                              ist.message.empty() ? "" : " - ",
                              ist.message.c_str());
            } else {
                std::snprintf(progBuf, sizeof(progBuf), "%d%%%s%s",
                              pct,
                              ist.message.empty() ? "" : " - ",
                              ist.message.c_str());
            }
            const std::string progLine(progBuf);
            list->addItem(new tsl::elm::CustomDrawer([itemLine, progLine, pct](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                const s32 bx = x + 4, by = y + 3, bw = w - 8, bh = h - 6;
                renderer->drawRect(bx, by, bw, bh, renderer->a(tsl::Color(0x6, 0x1, 0x1, 0xE)));
                renderer->drawRect(bx, by, bw, 2, renderer->a(tsl::Color(0xF, 0x3, 0x3, 0xF)));
                renderer->drawRect(bx, by + bh - 2, bw, 2, renderer->a(tsl::Color(0xF, 0x3, 0x3, 0xF)));
                renderer->drawRect(bx, by, 3, bh, renderer->a(tsl::Color(0xF, 0xC, 0x3, 0xF)));
                renderer->drawString("INSTALLING MODS - DO NOT SLEEP", false, bx + 10, by + 22, 16, renderer->a(tsl::Color(0xF, 0xC, 0x3, 0xF)));
                renderer->drawString("OR LAUNCH A GAME", false, bx + 10, by + 40, 15, renderer->a(tsl::Color(0xF, 0x4, 0x4, 0xF)));
                std::string il = itemLine.size() > 38 ? itemLine.substr(0, 37) + "~" : itemLine;
                std::string pl = progLine.size() > 40 ? progLine.substr(0, 39) + "~" : progLine;
                renderer->drawString(il, false, bx + 10, by + 60, 14, renderer->a(tsl::Color(0xF, 0xF, 0xF, 0xF)));
                renderer->drawString(pl, false, bx + 10, by + 78, 13, renderer->a(tsl::Color(0xD, 0xD, 0xD, 0xF)));
                const s32 pbx = bx + 10, pby = by + 86, pbw = bw - 20, pbh = 8;
                renderer->drawRect(pbx, pby, pbw, pbh, renderer->a(tsl::Color(0x3, 0x2, 0x2, 0xF)));
                const s32 fw = (pbw * pct) / 100;
                if (fw > 0) renderer->drawRect(pbx, pby, fw, pbh, renderer->a(tsl::Color(0x4, 0xF, 0x6, 0xF)));
            }), 106);
        } else if (m_installStatus.isPending() || installRequestPending()) {
            const std::string msg = m_installStatus.message.empty()
                ? "Waiting for PC app over Wi-Fi FTP..."
                : m_installStatus.message;
            list->addItem(new tsl::elm::CustomDrawer([msg](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                const s32 bx = x + 4, by = y + 3, bw = w - 8, bh = h - 6;
                renderer->drawRect(bx, by, bw, bh, renderer->a(tsl::Color(0x5, 0x4, 0x1, 0xD)));
                renderer->drawRect(bx, by, 3, bh, renderer->a(tsl::Color(0xF, 0xC, 0x3, 0xF)));
                renderer->drawString("Non-core install requested", false, bx + 10, by + 22, 16, renderer->a(tsl::Color(0xF, 0xC, 0x3, 0xF)));
                std::string m = msg.size() > 40 ? msg.substr(0, 39) + "~" : msg;
                renderer->drawString(m, false, bx + 10, by + 44, 14, renderer->a(tsl::Color(0xF, 0xF, 0xF, 0xF)));
            }), 60);
        } else if (m_installStatus.present && (m_installStatus.state == "done" || m_installStatus.state == "error")) {
            const bool isDone = (m_installStatus.state == "done");
            std::string body = m_installStatus.message;
            if (body.empty()) body = isDone ? "Non-core updates finished." : "Install could not complete.";
            if (!m_installStatus.skippedCore.empty()) {
                body += " Core skipped (use Reboot to Hekate Tools): " + m_installStatus.skippedCore + ".";
            }
            if (!m_installStatus.skippedLarge.empty()) {
                body += " Large pack (use Hekate USB): " + m_installStatus.skippedLarge + ".";
            }
            auto wrapped = updater::wrapText(body, 38);
            const s32 rowH = static_cast<s32>(34 + wrapped.size() * 18);
            list->addItem(new tsl::elm::CustomDrawer([isDone, wrapped](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                const s32 bx = x + 4, by = y + 3, bw = w - 8, bh = h - 6;
                const tsl::Color bg = isDone ? tsl::Color(0x1, 0x4, 0x2, 0xD) : tsl::Color(0x5, 0x1, 0x1, 0xD);
                const tsl::Color bd = isDone ? tsl::Color(0x4, 0xF, 0x6, 0xF) : tsl::Color(0xF, 0x4, 0x4, 0xF);
                renderer->drawRect(bx, by, bw, bh, renderer->a(bg));
                renderer->drawRect(bx, by, 3, bh, renderer->a(bd));
                renderer->drawString(isDone ? "PC Wi-Fi Install Complete" : "PC Wi-Fi Install Refused / Error",
                                     false, bx + 10, by + 22, 16, renderer->a(bd));
                s32 cy = by + 42;
                for (const auto& l : wrapped) {
                    renderer->drawString(l, false, bx + 10, cy, 14, renderer->a(tsl::Color(0xE, 0xE, 0xE, 0xF)));
                    cy += 18;
                }
            }), rowH);
        }

        if (g_activeTab == 0) {
            // ---------------- SWITCH MODS TAB ----------------
            const auto swItems = switchPendingList();
            const bool anyData = m_rich.present || m_status.state != updater::OverallState::Missing;
            const bool swUpdate = !swItems.empty();

            list->addItem(new tsl::elm::CustomDrawer([anyData, swUpdate, swItems](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                tsl::Color bgColor, borderColor, titleColor;
                std::string headline, subtitle;

                if (!anyData) {
                    bgColor     = tsl::Color(0x5, 0x4, 0x1, 0xC);
                    borderColor = tsl::Color(0xF, 0xB, 0x2, 0xF);
                    titleColor  = tsl::Color(0xF, 0xC, 0x3, 0xF);
                    headline    = "Status file not found";
                    subtitle    = "Run Check for Updates in PC app";
                } else if (swUpdate) {
                    bgColor     = tsl::Color(0x5, 0x1, 0x1, 0xC);
                    borderColor = tsl::Color(0xF, 0x3, 0x3, 0xF);
                    titleColor  = tsl::Color(0xF, 0x4, 0x4, 0xF);
                    headline    = "UPDATE NEEDED";
                    subtitle    = std::to_string(swItems.size()) +
                                  (swItems.size() == 1 ? " Switch update pending" : " Switch updates pending");
                } else {
                    bgColor     = tsl::Color(0x1, 0x4, 0x2, 0xC);
                    borderColor = tsl::Color(0x3, 0xD, 0x5, 0xF);
                    titleColor  = tsl::Color(0x4, 0xF, 0x6, 0xF);
                    headline    = "No update required thus far";
                    subtitle    = "All tracked Switch CFW & apps up to date";
                }

                const s32 pad = 4, bx = x + pad, by = y + pad, bw = w - pad * 2, bh = h - pad * 2;
                renderer->drawRect(bx, by, bw, bh, renderer->a(bgColor));
                renderer->drawRect(bx, by, bw, 2, renderer->a(borderColor));
                renderer->drawRect(bx, by + bh - 2, bw, 2, renderer->a(borderColor));
                renderer->drawRect(bx, by, 2, bh, renderer->a(borderColor));
                renderer->drawRect(bx + bw - 2, by, 2, bh, renderer->a(borderColor));
                renderer->drawString(headline, false, bx + 14, by + 32, 22, renderer->a(titleColor));
                renderer->drawString(subtitle, false, bx + 14, by + 58, 16, renderer->a(tsl::Color(0xD, 0xD, 0xD, 0xF)));
            }), 82);

            if (swUpdate) {
                list->addItem(new tsl::elm::CategoryHeader("Pending Switch Updates"));
                if (m_rich.present && !m_rich.switchUpdateEntries.empty()) {
                    for (const auto& e : m_rich.switchUpdateEntries) {
                        auto wrapped = updater::wrapText(e.displayLine, 36);
                        const s32 rowH = static_cast<s32>(16 + wrapped.size() * 20 + (updater::isUnsafeOrHigh(e.wifiSafe) && !e.wifiWarning.empty() ? 18 : 0));
                        const tsl::Color col = e.wifiSafe.empty() ? tsl::Color(0xF, 0xB, 0xB, 0xF) : safetyColor(e.wifiSafe);
                        const std::string warn = updater::isUnsafeOrHigh(e.wifiSafe) ? e.wifiWarning : "";
                        list->addItem(new tsl::elm::CustomDrawer([wrapped, col, warn](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                            s32 cy = y + 20;
                            for (size_t i = 0; i < wrapped.size(); ++i) {
                                std::string prefix = (i == 0) ? "\xE2\x80\xA2 " : "  ";
                                renderer->drawString(prefix + wrapped[i], false, x + 8, cy, 16, renderer->a(col));
                                cy += 20;
                            }
                            if (!warn.empty()) {
                                std::string wline = warn.size() > 38 ? warn.substr(0, 37) + "~" : warn;
                                renderer->drawString("  ! " + wline, false, x + 8, cy, 13, renderer->a(tsl::Color(0xF, 0x7, 0x7, 0xF)));
                            }
                        }), rowH);
                    }
                } else {
                    for (const auto& item : swItems) {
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
            }
        } else {
            // ---------------- SMASH MODS TAB ----------------
            const bool richOk = m_rich.present;
            const size_t smashPending = m_rich.smashUpdates.size();
            const int linkedGb = m_rich.linkedGbCount;

            list->addItem(new tsl::elm::CustomDrawer([richOk, smashPending, linkedGb](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                tsl::Color bgColor, borderColor, titleColor;
                std::string headline, subtitle;

                if (!richOk) {
                    bgColor     = tsl::Color(0x5, 0x4, 0x1, 0xC);
                    borderColor = tsl::Color(0xF, 0xB, 0x2, 0xF);
                    titleColor  = tsl::Color(0xF, 0xC, 0x3, 0xF);
                    headline    = "No Smash sync yet";
                    subtitle    = "Run Smash scan in PC app v1.4.0";
                } else if (smashPending > 0) {
                    bgColor     = tsl::Color(0x5, 0x1, 0x1, 0xC);
                    borderColor = tsl::Color(0xF, 0x3, 0x3, 0xF);
                    titleColor  = tsl::Color(0xF, 0x4, 0x4, 0xF);
                    headline    = "SMASH UPDATES READY";
                    subtitle    = std::to_string(smashPending) +
                                  (smashPending == 1 ? " update | " : " updates | ") +
                                  std::to_string(linkedGb) + " GameBanana linked";
                } else {
                    bgColor     = tsl::Color(0x1, 0x4, 0x2, 0xC);
                    borderColor = tsl::Color(0x3, 0xD, 0x5, 0xF);
                    titleColor  = tsl::Color(0x4, 0xF, 0x6, 0xF);
                    headline    = "Smash Mods up to date";
                    subtitle    = std::to_string(linkedGb) + " linked GameBanana mod" + (linkedGb == 1 ? "" : "s");
                }

                const s32 pad = 4, bx = x + pad, by = y + pad, bw = w - pad * 2, bh = h - pad * 2;
                renderer->drawRect(bx, by, bw, bh, renderer->a(bgColor));
                renderer->drawRect(bx, by, bw, 2, renderer->a(borderColor));
                renderer->drawRect(bx, by + bh - 2, bw, 2, renderer->a(borderColor));
                renderer->drawRect(bx, by, 2, bh, renderer->a(borderColor));
                renderer->drawRect(bx + bw - 2, by, 2, bh, renderer->a(borderColor));
                renderer->drawString(headline, false, bx + 14, by + 32, 21, renderer->a(titleColor));
                renderer->drawString(subtitle, false, bx + 14, by + 58, 16, renderer->a(tsl::Color(0xD, 0xD, 0xD, 0xF)));
            }), 82);

            if (richOk && !m_rich.smashUpdates.empty()) {
                list->addItem(new tsl::elm::CategoryHeader("Pending Smash & GameBanana Updates"));
                for (const auto& e : m_rich.smashUpdates) {
                    std::string tag = (e.kind == "gamebanana") ? "[GB" + (e.gbId.empty() ? "" : " #" + e.gbId) + "] " : "[Plugin] ";
                    std::string line = tag + e.name;
                    if (!e.installed.empty() || !e.latest.empty()) {
                        line += ": " + (e.installed.empty() ? "?" : e.installed) + " -> " + (e.latest.empty() ? "?" : e.latest);
                    }
                    if (!e.wifiLabel.empty()) line += " {" + e.wifiLabel + "}";
                    auto wrapped = updater::wrapText(line, 36);
                    const bool unsafe = updater::isUnsafeOrHigh(e.wifiSafe);
                    const s32 rowH = static_cast<s32>(16 + wrapped.size() * 20 + (unsafe && !e.wifiWarning.empty() ? 18 : 0));
                    const bool isGb = (e.kind == "gamebanana");
                    const tsl::Color col = !e.wifiSafe.empty() ? safetyColor(e.wifiSafe) : (isGb ? tsl::Color(0xF, 0xD, 0x7, 0xF) : tsl::Color(0xF, 0xB, 0xB, 0xF));
                    const std::string warn = unsafe ? e.wifiWarning : "";
                    list->addItem(new tsl::elm::CustomDrawer([wrapped, col, warn](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                        s32 cy = y + 20;
                        for (size_t i = 0; i < wrapped.size(); ++i) {
                            std::string prefix = (i == 0) ? "\xE2\x80\xA2 " : "  ";
                            renderer->drawString(prefix + wrapped[i], false, x + 8, cy, 16, renderer->a(col));
                            cy += 20;
                        }
                        if (!warn.empty()) {
                            std::string wline = warn.size() > 38 ? warn.substr(0, 37) + "~" : warn;
                            renderer->drawString("  ! " + wline, false, x + 8, cy, 13, renderer->a(tsl::Color(0xF, 0x7, 0x7, 0xF)));
                        }
                    }), rowH);
                }
            }

            if (richOk) {
                list->addItem(new tsl::elm::CategoryHeader("GameBanana Profile"));
                list->addItem(new tsl::elm::ListItem("Linked GameBanana Mods", std::to_string(linkedGb)));
                size_t shown = 0;
                for (const auto& g : m_rich.linkedGameBanana) {
                    if (shown >= 8) break;
                    std::string val = g.updateAvailable ? ("Update: " + g.latest) : (g.status.empty() ? "Installed" : g.status);
                    if (!g.wifiLabel.empty()) val = "[" + g.wifiLabel + "] " + val;
                    std::string label = g.name + (g.gbId.empty() ? "" : " (#" + g.gbId + ")");
                    if (label.size() > 26) label = label.substr(0, 25) + "~";
                    list->addItem(new tsl::elm::ListItem(label, val));
                    ++shown;
                }
            }
        }

        // Status details
        list->addItem(new tsl::elm::CategoryHeader("Status Details"));

        m_lastCheckedItem = new tsl::elm::ListItem("Last checked",
            !m_rich.lastChecked.empty() ? m_rich.lastChecked : m_status.lastChecked);
        list->addItem(m_lastCheckedItem);

        m_wifiLinkItem = new tsl::elm::ListItem("Wi-Fi Link", linkLabel(m_status));
        list->addItem(m_wifiLinkItem);

        m_lastPingedItem = new tsl::elm::ListItem("Last pinged", m_status.lastPinged);
        list->addItem(m_lastPingedItem);

        m_heartbeatItem = new tsl::elm::ListItem("Smash Heartbeat", m_heartbeat.summary);
        list->addItem(m_heartbeatItem);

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
            if (keys & KEY_A) return false;
            return false;
        });
        list->addItem(refreshItem);

        const bool requestPending = checkRequestPending();
        auto* requestItem = new tsl::elm::ListItem("Request PC Check", requestPending ? "Waiting for PC" : "");
        m_requestItem = requestItem;
        requestItem->setClickListener([](u64 keys) {
            if (keys & KEY_A) return false;
            return false;
        });
        list->addItem(requestItem);


        // v1.5.13: Install Non-Core Updates (PC Wi-Fi) - Home Menu only (no game running).
        std::vector<std::string> nonCoreList, coreList;
        collectNonCoreAndCore(nonCoreList, coreList);
        std::string installSub;
        if (m_installStatus.isActive()) installSub = "Installing...";
        else if (m_installStatus.isPending() || installRequestPending()) installSub = "Waiting for PC";
        else if (!m_homeMenu.onHomeMenu) installSub = "Home Menu only";
        else if (!nonCoreList.empty()) installSub = std::to_string(nonCoreList.size()) + " ready";
        else installSub = "PC Wi-Fi";
        auto* installNonCoreItem = new tsl::elm::ListItem("Install Non-Core Updates (PC Wi-Fi)", installSub);
        m_installNonCoreItem = installNonCoreItem;
        installNonCoreItem->setClickListener([](u64 keys) {
            if (keys & KEY_A) return false;
            return false;
        });
        list->addItem(installNonCoreItem);
        if (!m_homeMenu.onHomeMenu) {
            list->addItem(new tsl::elm::CustomDrawer([](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                renderer->drawString("Close game (Home Menu only) to install mods",
                                     false, x + 12, y + 19, 14, renderer->a(tsl::Color(0xF, 0x7, 0x7, 0xF)));
            }), 26);
        }

        // Reboot to Hekate Tools (USB SD Card mode) - permanent action.
        auto* hekateItem = new tsl::elm::ListItem("Reboot to Hekate Tools", nyxPresent() ? "USB SD mode" : "Hekate menu");
        m_hekateItem = hekateItem;
        hekateItem->setClickListener([](u64 keys) {
            if (keys & KEY_A) return false;
            return false;
        });
        list->addItem(hekateItem);
        if (requestPending) {
            list->addItem(new tsl::elm::CustomDrawer([](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                renderer->drawString("Check requested — waiting for PC app...",
                                     false, x + 12, y + 20, 15, renderer->a(tsl::Color(0xF, 0xC, 0x3, 0xF)));
            }), 28);
        }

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

        list->addItem(new tsl::elm::CustomDrawer([](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
            renderer->drawString("D-Pad only: Up/Down move | Tap L/R tab | Hold R/L action",
                                 false, x + 8, y + 22, 14, renderer->a(tsl::Color(0x9, 0x9, 0x9, 0xF)));
        }), 34);

        frame->setContent(list);
        return frame;
    }

    std::vector<UnsafeWarningItem> collectUnsafePending() const {
        std::vector<UnsafeWarningItem> out;
        if (g_activeTab == 0) {
            for (const auto& e : m_rich.switchUpdateEntries) {
                if (updater::isUnsafeOrHigh(e.wifiSafe))
                    out.push_back({ e.name, e.wifiLabel, e.wifiWarning });
            }
        } else {
            for (const auto& e : m_rich.smashUpdates) {
                if (updater::isUnsafeOrHigh(e.wifiSafe))
                    out.push_back({ e.name, e.wifiLabel, e.wifiWarning });
            }
        }
        return out;
    }

    void activateFocused() {
        tsl::elm::Element* f = this->getFocusedElement();
        const u64 now = armTicksToNs(armGetSystemTick());
        if (f != nullptr && f == m_requestItem) {
            auto unsafeItems = collectUnsafePending();
            if (!unsafeItems.empty()) {
                g_pendingUnsafeWarnings = std::move(unsafeItems);
                resetHold();
                tsl::swapTo<SafetyConfirmGui>();
                return;
            }
            const bool ok = writeCheckRequest();
            g_hold.confirm = ok ? "Check requested" : "Could not write request";
            g_hold.confirmUntilNs = now + kDpadConfirmNs;
            tsl::swapTo<SwitchUpdaterGui>();
        } else if (f != nullptr && f == m_installNonCoreItem) {
            const HomeMenuCheck liveHome = checkHomeMenuStatus();
            if (!liveHome.onHomeMenu) {
                g_hold.confirm = "Close game (Home Menu only) to install mods";
                g_hold.confirmUntilNs = now + 2'500'000'000ULL;
                return;
            }
            if (m_installStatus.isActive()) {
                g_hold.confirm = "Install already in progress";
                g_hold.confirmUntilNs = now + kDpadConfirmNs;
                return;
            }
            collectNonCoreAndCore(g_pendingNonCoreItems, g_pendingCoreItems);
            g_installConfirmError.clear();
            resetHold();
            tsl::changeTo<InstallNonCoreConfirmGui>();
            return;
        } else if (f != nullptr && f == m_hekateItem) {
            g_hekateConfirmFromPrompt = false;
            g_hekateConfirmSig = updateSignature();
            g_hekateConfirmError.clear();
            resetHold();
            tsl::changeTo<HekateRebootConfirmGui>();
            return;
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
            // Short tap (< 0.6s) released before hold fired -> switch Switch Mods <-> Smash Mods tab!
            if (g_hold.dir != DpadHoldDir::None && !g_hold.fired && !updown && others == 0) {
                const int nextTab = (g_hold.dir == DpadHoldDir::Right) ? 1 : 0;
                resetHold();
                if (nextTab != g_activeTab) {
                    g_activeTab = nextTab;
                    tsl::swapTo<SwitchUpdaterGui>();
                    return true;
                }
            }
            resetHold();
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
            const u64 elapsed = (now >= g_hold.startNs) ? (now - g_hold.startNs) : 0ULL;
            g_hold.progress = std::min(1.0f, static_cast<float>(elapsed) / static_cast<float>(kDpadHoldNs));
            if (elapsed >= kDpadHoldNs) {
                g_hold.fired = true;
                g_hold.progress = 1.0f;
                if (dir == DpadHoldDir::Right) {
                    activateFocused();
                    return true;
                } else {
                    g_hold.confirm.clear();
                    tsl::goBack();
                    return true;
                }
            }
        }
        return true;
    }

    virtual void update() override {
        if (g_overlayShownAgain) {
            g_overlayShownAgain = false;
            m_promptChecked = false;
        }
        if (g_requestRefresh.exchange(false, std::memory_order_acq_rel)) {
            tsl::swapTo<SwitchUpdaterGui>();
            return;
        }
        if (!m_promptChecked) {
            m_promptChecked = true;
            if (maybeShowHekatePrompt()) return;
        }
        const u64 nowTick = armGetSystemTick();
        const u64 elapsedNs = armTicksToNs(nowTick - m_lastAutoRefreshTick);
        const u64 refreshIntervalNs = (m_installStatus.isActive() || m_installStatus.isPending() || installRequestPending())
            ? 1'000'000'000ULL
            : 3'000'000'000ULL;
        if (elapsedNs >= refreshIntervalNs) {
            auto prevState = m_status.state;
            auto prevCount = m_status.items.size();
            auto prevRichSw = m_rich.switchUpdates.size();
            auto prevRichSm = m_rich.smashUpdates.size();
            auto prevFtp = m_ftpHeader;
            auto prevHint = troubleshootHint(m_status);
            auto prevInstallSig = m_installStatus.signature();
            auto prevHome = m_homeMenu.onHomeMenu;
            reloadData();
            if (m_status.state != prevState || m_status.items.size() != prevCount ||
                m_rich.switchUpdates.size() != prevRichSw || m_rich.smashUpdates.size() != prevRichSm ||
                m_ftpHeader != prevFtp || troubleshootHint(m_status) != prevHint ||
                m_installStatus.signature() != prevInstallSig || m_homeMenu.onHomeMenu != prevHome) {
                tsl::swapTo<SwitchUpdaterGui>();
            } else {
                updateDynamicValues();
            }
        }
    }
};

bool SafetyConfirmGui::handleInput(u64 keysDown, u64 keysHeld, const HidTouchState &touchPos,
                                   HidAnalogStickState joyStickPosLeft, HidAnalogStickState joyStickPosRight) {
    (void)touchPos; (void)joyStickPosLeft; (void)joyStickPosRight; (void)keysDown;
    constexpr u64 kFace = HidNpadButton_A | HidNpadButton_B | HidNpadButton_X | HidNpadButton_Y;
    if ((keysDown | keysHeld) & kFace) { resetHold(); return true; }
    const bool right = (keysHeld & HidNpadButton_Right) != 0;
    const bool left  = (keysHeld & HidNpadButton_Left) != 0;
    const bool updown = ((keysHeld & (HidNpadButton_Up | HidNpadButton_Down)) != 0);
    const u64 others = keysHeld & ~(HidNpadButton_Right | HidNpadButton_Left) & 0xFFFF;
    const u64 now = armTicksToNs(armGetSystemTick());

    DpadHoldDir dir = DpadHoldDir::None;
    if (right && !left && !updown && others == 0) dir = DpadHoldDir::Right;
    else if (left && !right && !updown && others == 0) dir = DpadHoldDir::Left;
    if (dir == DpadHoldDir::None) { resetHold(); return false; }

    if (g_hold.dir != dir) { g_hold.dir = dir; g_hold.startNs = now; g_hold.fired = false; g_hold.progress = 0.0f; }
    if (!g_hold.fired) {
        const u64 elapsed = (now >= g_hold.startNs) ? (now - g_hold.startNs) : 0ULL;
        g_hold.progress = std::min(1.0f, static_cast<float>(elapsed) / static_cast<float>(kDpadHoldNs));
        if (elapsed >= kDpadHoldNs) {
            g_hold.fired = true;
            g_hold.progress = 1.0f;
            if (dir == DpadHoldDir::Right) {
                const bool ok = writeCheckRequest();
                g_hold.confirm = ok ? "Confirmed — check requested" : "Could not write request";
                g_hold.confirmUntilNs = now + kDpadConfirmNs;
            } else {
                g_hold.confirm = "Cancelled — nothing requested";
                g_hold.confirmUntilNs = now + kDpadConfirmNs;
            }
            g_pendingUnsafeWarnings.clear();
            tsl::swapTo<SwitchUpdaterGui>();
        }
    }
    return true;
}

// Reboot to Hekate Tools confirmation (D-Pad only):
//   Hold D-Pad RIGHT (0.6s): reboot to Hekate USB Tools SD Card mode
//   Hold D-Pad LEFT  (0.6s): cancel / dismiss (returns to the main overlay)
class HekateRebootConfirmGui : public tsl::Gui {
public:
    virtual tsl::elm::Element* createUI() override {
        auto* frame = new DpadOverlayFrame(g_hekateConfirmFromPrompt ? "Updates Available" : "Reboot to Hekate Tools",
                                           kOverlayVersion);
        auto* list = new tsl::elm::List();

        const bool prompt = g_hekateConfirmFromPrompt;
        const std::string payload = findHekatePayload();
        const bool nyx = nyxPresent();
        const std::string err = g_hekateConfirmError;

        list->addItem(new tsl::elm::CustomDrawer([prompt, payload, nyx](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
            const s32 bx = x + 4, by = y + 4, bw = w - 8, bh = h - 8;
            renderer->drawRect(bx, by, bw, bh, renderer->a(tsl::Color(0x1, 0x3, 0x4, 0xE)));
            renderer->drawRect(bx, by, bw, 2, renderer->a(tsl::Color(0x4, 0xD, 0xF, 0xF)));
            renderer->drawRect(bx, by + bh - 2, bw, 2, renderer->a(tsl::Color(0x4, 0xD, 0xF, 0xF)));
            if (prompt) {
                renderer->drawString("Updates available \xE2\x80\x94", false, bx + 12, by + 28, 19, renderer->a(tsl::Color(0xF, 0xC, 0x3, 0xF)));
                renderer->drawString("Reboot to Hekate Tools (USB SD Card mode)?", false, bx + 12, by + 54, 16, renderer->a(tsl::Color(0xF, 0xF, 0xF, 0xF)));
            } else {
                renderer->drawString("Reboot to Hekate Tools", false, bx + 12, by + 28, 19, renderer->a(tsl::Color(0x4, 0xD, 0xF, 0xF)));
                renderer->drawString("(USB SD Card mode) now?", false, bx + 12, by + 54, 16, renderer->a(tsl::Color(0xF, 0xF, 0xF, 0xF)));
            }
            std::string src = payload.empty() ? "Payload: none found on SD card" : ("Payload: " + payload.substr(6));
            renderer->drawString(src, false, bx + 12, by + 80, 14, renderer->a(payload.empty() ? tsl::Color(0xF, 0x4, 0x4, 0xF) : tsl::Color(0xB, 0xB, 0xC, 0xF)));
            renderer->drawString(nyx ? "nyx.bin found: SD card mounts over USB automatically"
                                     : "nyx.bin missing: boots to the normal Hekate menu",
                                 false, bx + 12, by + 100, 14, renderer->a(nyx ? tsl::Color(0x4, 0xF, 0x6, 0xF) : tsl::Color(0xF, 0xC, 0x3, 0xF)));
        }), 116);

        list->addItem(new tsl::elm::CustomDrawer([](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
            renderer->drawString("Hold D-Pad RIGHT (0.6s): Reboot to Hekate Tools", false, x + 8, y + 22, 15, renderer->a(tsl::Color(0x4, 0xD, 0xF, 0xF)));
            renderer->drawString("Hold D-Pad LEFT  (0.6s): Not now / Go Back", false, x + 8, y + 44, 15, renderer->a(tsl::Color(0x4, 0xF, 0x6, 0xF)));
            renderer->drawString("Close any running game first. The PC app can then", false, x + 8, y + 72, 14, renderer->a(tsl::Color(0xB, 0xB, 0xC, 0xF)));
            renderer->drawString("push updates to the SD card safely over USB.", false, x + 8, y + 90, 14, renderer->a(tsl::Color(0xB, 0xB, 0xC, 0xF)));
            if (g_hekateConfirmFromPrompt && g_hekatePromptHasNonCore) {
                renderer->drawString("Tip: Non-core mods can install over Wi-Fi in Actions.", false, x + 8, y + 112, 13, renderer->a(tsl::Color(0x4, 0xF, 0x6, 0xF)));
            }
        }), (g_hekateConfirmFromPrompt && g_hekatePromptHasNonCore) ? 124 : 104);

        if (!err.empty()) {
            auto wrapped = updater::wrapText(err, 38);
            const s32 rowH = static_cast<s32>(16 + wrapped.size() * 19);
            list->addItem(new tsl::elm::CustomDrawer([wrapped](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                renderer->drawRect(x + 4, y + 2, w - 8, h - 4, renderer->a(tsl::Color(0x5, 0x1, 0x1, 0xC)));
                s32 cy = y + 22;
                for (const auto& l : wrapped) {
                    renderer->drawString(l, false, x + 12, cy, 15, renderer->a(tsl::Color(0xF, 0xA, 0xA, 0xF)));
                    cy += 19;
                }
            }), rowH);
        }

        frame->setContent(list);
        return frame;
    }

    virtual bool handleInput(u64 keysDown, u64 keysHeld, const HidTouchState &touchPos,
                             HidAnalogStickState joyStickPosLeft, HidAnalogStickState joyStickPosRight) override {
        (void)touchPos; (void)joyStickPosLeft; (void)joyStickPosRight; (void)keysDown;
        constexpr u64 kFace = HidNpadButton_A | HidNpadButton_B | HidNpadButton_X | HidNpadButton_Y;
        if ((keysDown | keysHeld) & kFace) { resetHold(); return true; }
        const bool right = (keysHeld & HidNpadButton_Right) != 0;
        const bool left  = (keysHeld & HidNpadButton_Left) != 0;
        const bool updown = ((keysHeld & (HidNpadButton_Up | HidNpadButton_Down)) != 0);
        const u64 others = keysHeld & ~(HidNpadButton_Right | HidNpadButton_Left) & 0xFFFF;
        const u64 now = armTicksToNs(armGetSystemTick());

        DpadHoldDir dir = DpadHoldDir::None;
        if (right && !left && !updown && others == 0) dir = DpadHoldDir::Right;
        else if (left && !right && !updown && others == 0) dir = DpadHoldDir::Left;
        if (dir == DpadHoldDir::None) { resetHold(); return true; }

        if (g_hold.dir != dir) { g_hold.dir = dir; g_hold.startNs = now; g_hold.fired = false; g_hold.progress = 0.0f; }
        if (!g_hold.fired) {
            const u64 elapsed = (now >= g_hold.startNs) ? (now - g_hold.startNs) : 0ULL;
            g_hold.progress = std::min(1.0f, static_cast<float>(elapsed) / static_cast<float>(kDpadHoldNs));
            if (elapsed >= kDpadHoldNs) {
                g_hold.fired = true;
                g_hold.progress = 1.0f;
                if (dir == DpadHoldDir::Right) {
                    const HekateRebootResult rr = rebootToHekateTools();
                    g_hold.confirm = rr.message;
                    g_hold.confirmUntilNs = now + 4'000'000'000ULL;
                    if (!rr.ok) {
                        g_hekateConfirmError = rr.message;
                        resetHold();
                        tsl::swapTo<HekateRebootConfirmGui>();
                    }
                    return true;
                }
                // Dismiss: never re-pop for this status/session.
                g_hekatePromptDismissedSig = g_hekateConfirmSig;
                g_hekatePromptShownOnce = true;
                g_hekateConfirmError.clear();
                g_hold.confirm = "Cancelled \xE2\x80\x94 staying in HOS";
                g_hold.confirmUntilNs = now + kDpadConfirmNs;
                resetHold();
                tsl::goBack();
                return true;
            }
        }
        return true;
    }
};


// v1.5.13: Non-core mod install confirmation (100% D-Pad only, Home Menu gate enforced).
class InstallNonCoreConfirmGui : public tsl::Gui {
public:
    virtual tsl::elm::Element* createUI() override {
        auto* frame = new DpadOverlayFrame("Install Non-Core Updates", kOverlayVersion);
        auto* list = new tsl::elm::List();
        const HomeMenuCheck home = checkHomeMenuStatus();
        const size_t ncCount = g_pendingNonCoreItems.size();
        const size_t coreCount = g_pendingCoreItems.size();
        const std::string err = g_installConfirmError;

        list->addItem(new tsl::elm::CustomDrawer([home, ncCount, coreCount](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
            const s32 bx = x + 4, by = y + 4, bw = w - 8, bh = h - 8;
            renderer->drawRect(bx, by, bw, bh, renderer->a(tsl::Color(0x1, 0x3, 0x2, 0xE)));
            renderer->drawRect(bx, by, bw, 2, renderer->a(tsl::Color(0x4, 0xF, 0x6, 0xF)));
            renderer->drawRect(bx, by + bh - 2, bw, 2, renderer->a(tsl::Color(0x4, 0xF, 0x6, 0xF)));
            renderer->drawString("Install Non-Core Mods (PC Wi-Fi)", false, bx + 12, by + 26, 17, renderer->a(tsl::Color(0x4, 0xF, 0x6, 0xF)));
            std::string line1 = ncCount > 0
                ? (std::to_string(ncCount) + " non-core update(s) ready for Wi-Fi FTP")
                : "Request PC app to push any non-core updates";
            renderer->drawString(line1, false, bx + 12, by + 50, 14, renderer->a(tsl::Color(0xF, 0xF, 0xF, 0xF)));
            renderer->drawString(home.onHomeMenu ? "Home Menu verified: no game running"
                                                 : "Close game (Home Menu only) to install mods",
                                 false, bx + 12, by + 72, 14,
                                 renderer->a(home.onHomeMenu ? tsl::Color(0x4, 0xF, 0x6, 0xF) : tsl::Color(0xF, 0x4, 0x4, 0xF)));
            if (coreCount > 0) {
                std::string cmsg = std::to_string(coreCount) + " core update(s) stay on Reboot to Hekate Tools";
                renderer->drawString(cmsg, false, bx + 12, by + 94, 13, renderer->a(tsl::Color(0xF, 0xC, 0x3, 0xF)));
            }
        }), coreCount > 0 ? 112 : 92);

        if (!g_pendingNonCoreItems.empty()) {
            list->addItem(new tsl::elm::CategoryHeader("Non-Core Items"));
            size_t shown = 0;
            for (const auto& name : g_pendingNonCoreItems) {
                if (shown >= 6) break;
                std::string label = name.size() > 34 ? name.substr(0, 33) + "~" : name;
                list->addItem(new tsl::elm::ListItem(label, "Wi-Fi"));
                ++shown;
            }
        }

        list->addItem(new tsl::elm::CustomDrawer([](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
            renderer->drawString("Hold D-Pad RIGHT (0.6s): Request PC Wi-Fi Install", false, x + 8, y + 22, 14, renderer->a(tsl::Color(0x4, 0xF, 0x6, 0xF)));
            renderer->drawString("Hold D-Pad LEFT  (0.6s): Cancel / Go Back", false, x + 8, y + 44, 14, renderer->a(tsl::Color(0xF, 0xC, 0x3, 0xF)));
            renderer->drawString("Allowed: Smash mods, Skyline plugins, homebrew, overlays.", false, x + 8, y + 70, 13, renderer->a(tsl::Color(0xB, 0xB, 0xC, 0xF)));
            renderer->drawString("Core CFW & large packs use Reboot to Hekate Tools (USB).", false, x + 8, y + 88, 13, renderer->a(tsl::Color(0xB, 0xB, 0xC, 0xF)));
        }), 104);

        if (!err.empty()) {
            auto wrapped = updater::wrapText(err, 38);
            const s32 rowH = static_cast<s32>(16 + wrapped.size() * 19);
            list->addItem(new tsl::elm::CustomDrawer([wrapped](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
                renderer->drawRect(x + 4, y + 2, w - 8, h - 4, renderer->a(tsl::Color(0x5, 0x1, 0x1, 0xC)));
                s32 cy = y + 22;
                for (const auto& l : wrapped) {
                    renderer->drawString(l, false, x + 12, cy, 14, renderer->a(tsl::Color(0xF, 0xA, 0xA, 0xF)));
                    cy += 19;
                }
            }), rowH);
        }

        frame->setContent(list);
        return frame;
    }

    virtual bool handleInput(u64 keysDown, u64 keysHeld, const HidTouchState &touchPos,
                             HidAnalogStickState joyStickPosLeft, HidAnalogStickState joyStickPosRight) override {
        (void)touchPos; (void)joyStickPosLeft; (void)joyStickPosRight; (void)keysDown;
        constexpr u64 kFace = HidNpadButton_A | HidNpadButton_B | HidNpadButton_X | HidNpadButton_Y;
        if ((keysDown | keysHeld) & kFace) { resetHold(); return true; }
        const bool right = (keysHeld & HidNpadButton_Right) != 0;
        const bool left  = (keysHeld & HidNpadButton_Left) != 0;
        const bool updown = ((keysHeld & (HidNpadButton_Up | HidNpadButton_Down)) != 0);
        const u64 others = keysHeld & ~(HidNpadButton_Right | HidNpadButton_Left) & 0xFFFF;
        const u64 now = armTicksToNs(armGetSystemTick());

        DpadHoldDir dir = DpadHoldDir::None;
        if (right && !left && !updown && others == 0) dir = DpadHoldDir::Right;
        else if (left && !right && !updown && others == 0) dir = DpadHoldDir::Left;
        if (dir == DpadHoldDir::None) { resetHold(); return true; }

        if (g_hold.dir != dir) { g_hold.dir = dir; g_hold.startNs = now; g_hold.fired = false; g_hold.progress = 0.0f; }
        if (!g_hold.fired) {
            const u64 elapsed = (now >= g_hold.startNs) ? (now - g_hold.startNs) : 0ULL;
            g_hold.progress = std::min(1.0f, static_cast<float>(elapsed) / static_cast<float>(kDpadHoldNs));
            if (elapsed >= kDpadHoldNs) {
                g_hold.fired = true;
                g_hold.progress = 1.0f;
                if (dir == DpadHoldDir::Right) {
                    const HomeMenuCheck liveHome = checkHomeMenuStatus();
                    if (!liveHome.onHomeMenu) {
                        g_installConfirmError = "Close game (Home Menu only) to install mods";
                        resetHold();
                        tsl::swapTo<InstallNonCoreConfirmGui>();
                        return true;
                    }
                    const bool ok = writeInstallRequest(g_pendingNonCoreItems);
                    if (!ok) {
                        g_installConfirmError = "Could not write install_request.txt to SD card";
                        resetHold();
                        tsl::swapTo<InstallNonCoreConfirmGui>();
                        return true;
                    }
                    g_hold.confirm = "Waiting for PC app over Wi-Fi FTP...";
                    g_hold.confirmUntilNs = now + 2'500'000'000ULL;
                    resetHold();
                    tsl::goBack();
                    return true;
                }
                g_installConfirmError.clear();
                g_hold.confirm = "Cancelled";
                g_hold.confirmUntilNs = now + kDpadConfirmNs;
                resetHold();
                tsl::goBack();
                return true;
            }
        }
        return true;
    }
};

class SwitchUpdaterOverlay : public tsl::Overlay {
public:
    virtual void initServices() override {
        ult::useStickNavigation = false;
        tsl::overrideBackButton = true;
        g_nifmOk = R_SUCCEEDED(nifmInitialize(NifmServiceType_User));
    }
    virtual void exitServices() override {
        if (g_nifmOk) {
            nifmExit();
            g_nifmOk = false;
        }
    }

    virtual void onShow() override {
        writeConsoleInfo();
        g_overlayShownAgain = true;
        g_requestRefresh.store(true, std::memory_order_release);
        resetHold();
    }

    virtual void onHide() override {}

    virtual std::unique_ptr<tsl::Gui> loadInitialGui() override {
        writeConsoleInfo();
        return initially<SwitchUpdaterGui>();
    }
};

} // namespace

int main(int argc, char** argv) {
    return tsl::loop<SwitchUpdaterOverlay>(argc, argv);
}
