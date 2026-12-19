#define TESLA_INIT_IMPL
#include <tesla.hpp>
#include "status_parser.hpp"

#include <atomic>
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
        auto* frame = new tsl::elm::OverlayFrame("Switch Auto-Updater", "v1.0.0");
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
        refreshItem->setClickListener([](u64 keys) {
            if (keys & KEY_A) {
                tsl::swapTo<SwitchUpdaterGui>();
                return true;
            }
            return false;
        });
        list->addItem(refreshItem);

        // Hint footer
        list->addItem(new tsl::elm::CustomDrawer([](tsl::gfx::Renderer* renderer, s32 x, s32 y, s32 w, s32 h) {
            renderer->drawString("R + D-Pad Up: Toggle  |  A: Refresh  |  B: Back",
                                 false, x + 8, y + 22, 14, renderer->a(tsl::Color(0x9, 0x9, 0x9, 0xF)));
        }), 34);

        frame->setContent(list);
        return frame;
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
    virtual void initServices() override {}
    virtual void exitServices() override {}

    virtual void onShow() override {
        g_requestRefresh.store(true, std::memory_order_release);
    }

    virtual void onHide() override {}

    virtual std::unique_ptr<tsl::Gui> loadInitialGui() override {
        return initially<SwitchUpdaterGui>();
    }
};

} // namespace

int main(int argc, char** argv) {
    return tsl::loop<SwitchUpdaterOverlay>(argc, argv);
}
