import {
  ButtonItem,
  DropdownItem,
  Focusable,
  PanelSection,
  PanelSectionRow,
  Router,
  SliderField,
  TextField,
  ToggleField,
  definePlugin,
  showModal,
  staticClasses,
} from "@decky/ui";
import { addEventListener, callable, removeEventListener } from "@decky/api";
import { FC, useEffect, useState } from "react";
import { FaGamepad } from "react-icons/fa";

interface PluginSettings {
  local_aux_enabled: boolean;
  only_plug_in_game: boolean;
  force_plug_test: boolean;
  enable_haptics: boolean;
  use_per_game_profile: boolean;
  stream_to_pc_enabled: boolean;
  auto_stream_with_moonlight: boolean;
  pc_host: string;
  pc_port: number;
  stream_hz: number;
  pc_xinput_mode: "auto" | "udp_only" | "always_x360";
  stream_steam_button: boolean;
  stream_qam_button: boolean;
  local_udp_enabled: boolean;
  expose_local_udp_lan: boolean;
}

interface AuxProfile {
  left_pad_mode: string;
  right_pad_mode: string;
  left_pad_sensitivity: number;
  right_pad_sensitivity: number;
  invert_lx: boolean;
  invert_ly: boolean;
  invert_rx: boolean;
  invert_ry: boolean;
  pad_click_centers_relative: boolean;
  pressure_axes_enabled: boolean;
  aux_axes_mode: string;
  gyro_sensitivity: number;
  back_grips_enabled: boolean;
  pad_buttons_enabled: boolean;
  force_detents_enabled: boolean;
  extra_buttons_enabled: boolean;
  shift_grip: string;
}

interface SavedHost {
  host: string;
  port: number;
  hostname: string;
  paired: boolean;
  paired_at: number;
}

interface PairingInfo {
  state: string;
  host: string;
  port: number;
  pin: string;
  attempts_remaining: number;
  seconds_left: number;
  pc_hostname: string;
  message: string;
}

interface PluginStatus {
  hid_open: boolean;
  hid_path: string;
  hid_hz: number;
  battery_pct: number;
  uhid_plugged: boolean;
  uhid_error: string;
  axes: number[];
  buttons_lo: number;
  buttons_hi: number;
  running_app_id: string;
  running_app_name: string;
  active_profile_key: string;
  streamer_active: boolean;
  streamer_name: string;
  pc_connected: boolean;
  pc_hostname: string;
  pc_vigem_plugged: boolean;
  pc_vigem_serial: number;
  pc_external_x360_suppressed: boolean;
  pc_pin_required: boolean;
  pc_is_paired: boolean;
  needs_pairing: boolean;
  tx_pps: number;
  capture_open: boolean;
  device_id: string;
  device_name: string;
  saved_hosts: SavedHost[];
  pairing: PairingInfo;
  settings: PluginSettings;
  profile: AuxProfile;
}

interface DiscoveredPc {
  ip: string;
  port: number;
  hostname: string;
  vigem_plugged: boolean;
  vigem_serial: number;
  pin_required: boolean;
  is_paired: boolean;
  external_x360_suppressed: boolean;
}

const getStatus = callable<[], PluginStatus>("get_status");
const updateSettings = callable<[Partial<PluginSettings>], PluginStatus>("update_settings");
const updateProfile = callable<[string, Partial<AuxProfile>], PluginStatus>("update_profile");
const resetProfile = callable<[string], PluginStatus>("reset_profile");
const setAppState = callable<[string, string, boolean], boolean>("set_app_state");
const setCaptureOverlayOpen = callable<[boolean], boolean>("set_capture_overlay_open");
const discoverPcs = callable<[], { pcs: DiscoveredPc[] }>("discover_pcs");
const connectHost = callable<[string, number], { ok: boolean; error?: string; needs_pin?: boolean; pairing?: PairingInfo; status?: PluginStatus }>("connect_host");
const disconnectHost = callable<[], PluginStatus>("disconnect_host");
const startPairing = callable<[string, number], { ok: boolean; error?: string; pairing?: PairingInfo }>("start_pairing");
const cancelPairing = callable<[], PairingInfo>("cancel_pairing");
const forgetHost = callable<[string], PluginStatus>("forget_host");
const testHaptic = callable<[number], boolean>("test_haptic");

const CUSTOM_HOST_VALUE = "__custom__";

const PAD_MODE_OPTIONS = [
  { data: "Off", label: "Off" },
  { data: "HoldRelative", label: "Hold / Relative (Throttle, Trim)" },
  { data: "HoldAbsolute", label: "Hold Absolute" },
  { data: "SpringCenter", label: "Spring Center" },
  { data: "ClickGrid3x3", label: "3×3 Click Button Grid" },
  { data: "TouchGrid3x3", label: "3×3 Touch Button Grid" },
];

const AUX_AXIS_OPTIONS = [
  { data: "Off", label: "Off" },
  { data: "GyroPitchRoll", label: "Gyro Pitch / Roll" },
  { data: "GyroPitchYaw", label: "Gyro Pitch / Yaw" },
  { data: "TriggersLR", label: "Triggers L / R" },
];

const SHIFT_GRIP_OPTIONS = [
  { data: "None", label: "None" },
  { data: "L4", label: "L4 (Shifts Buttons 1–24 → 41–64)" },
  { data: "L5", label: "L5 (Shifts Buttons 1–24 → 41–64)" },
  { data: "R4", label: "R4 (Shifts Buttons 1–24 → 41–64)" },
  { data: "R5", label: "R5 (Shifts Buttons 1–24 → 41–64)" },
];

const XINPUT_MODE_OPTIONS = [
  { data: "auto", label: "Auto (No dup 360 w/ Apollo/Moonlight)" },
  { data: "udp_only", label: "Augmented UDP Only (Never create 360)" },
  { data: "always_x360", label: "Always Create PC Xbox 360" },
];

function getRunningAppInfo(): { appId: string; appName: string } {
  try {
    const app = (Router as any)?.MainRunningApp;
    if (app && app.appid) {
      return {
        appId: String(app.appid),
        appName: String(app.display_name || `App ${app.appid}`),
      };
    }
  } catch {
    // ignore
  }
  return { appId: "", appName: "" };
}

const PinPairingModal: FC<{ host: string; port: number; initial: PairingInfo; closeModal?: () => void }> = ({
  host,
  port,
  initial,
  closeModal,
}) => {
  const [info, setInfo] = useState<PairingInfo>(initial);

  useEffect(() => {
    let alive = true;
    const poll = async () => {
      try {
        const s = await getStatus();
        if (!alive) return;
        setInfo(s.pairing);
        if (s.pairing.state === "paired") {
          window.setTimeout(() => {
            if (closeModal) closeModal();
          }, 1100);
        }
      } catch {
        // ignore
      }
    };
    const onPairUpdate = (p: PairingInfo) => {
      if (!alive || !p) return;
      setInfo(p);
      if (p.state === "paired") {
        window.setTimeout(() => {
          if (closeModal) closeModal();
        }, 1100);
      }
    };
    addEventListener("flight_aux_pair_update", onPairUpdate);
    const id = window.setInterval(poll, 500);
    return () => {
      alive = false;
      window.clearInterval(id);
      removeEventListener("flight_aux_pair_update", onPairUpdate);
    };
  }, [closeModal]);

  const pinDisplay = info.pin ? info.pin.split("").join("  ") : "----";
  const isPaired = info.state === "paired";
  const isWarn = info.state === "wrong_pin" || info.state === "expired";

  return (
    <Focusable
      style={{
        backgroundColor: "#141923",
        border: "1px solid #2c3a4f",
        borderRadius: "12px",
        padding: "24px 28px",
        color: "#e6edf3",
        textAlign: "center",
        minWidth: "380px",
      }}
    >
      <div style={{ fontSize: "19px", fontWeight: 700, marginBottom: "6px" }}>
        Pair Steam Deck with PC
      </div>
      <div style={{ fontSize: "13px", color: "#9db0c4", marginBottom: "18px" }}>
        Target: <b>{info.pc_hostname || host}</b> ({host}:{port})
      </div>

      {isPaired ? (
        <div
          style={{
            fontSize: "24px",
            fontWeight: 700,
            color: "#4cc38a",
            padding: "18px 0",
          }}
        >
          Paired & Connected!
        </div>
      ) : (
        <>
          <div
            style={{
              fontSize: "40px",
              fontWeight: 800,
              letterSpacing: "4px",
              fontFamily: "monospace",
              color: "#ffffff",
              backgroundColor: "#0c1118",
              border: "2px solid #1a9fff",
              borderRadius: "10px",
              padding: "12px 18px",
              marginBottom: "14px",
            }}
          >
            {pinDisplay}
          </div>
          <div style={{ fontSize: "13px", color: "#b6c5d6", lineHeight: 1.45, marginBottom: "10px" }}>
            On your Windows PC, right-click the <b>Steam Controller (Xinput)</b> system tray icon and select <b>Enter PIN...</b>
          </div>
          <div style={{ fontSize: "12px", color: isWarn ? "#ff8b7b" : "#7f92a6", marginBottom: "18px" }}>
            {info.message}
            {info.seconds_left > 0 ? ` • ${info.seconds_left}s left` : ""}
          </div>
        </>
      )}

      <div style={{ display: "flex", gap: "12px", justifyContent: "center" }}>
        {!isPaired && (
          <div
            onClick={async () => {
              const res = await startPairing(host, port);
              if (res.pairing) setInfo(res.pairing);
            }}
            style={{
              padding: "9px 18px",
              borderRadius: "8px",
              backgroundColor: "#263447",
              color: "#e6edf3",
              fontWeight: 600,
              cursor: "pointer",
            }}
          >
            New PIN
          </div>
        )}
        <div
          onClick={async () => {
            if (!isPaired) await cancelPairing();
            if (closeModal) closeModal();
          }}
          style={{
            padding: "9px 22px",
            borderRadius: "8px",
            backgroundColor: isPaired ? "#1f7a4c" : "#3a4556",
            color: "#ffffff",
            fontWeight: 600,
            cursor: "pointer",
          }}
        >
          {isPaired ? "Done" : "Cancel"}
        </div>
      </div>
    </Focusable>
  );
};

const CaptureOverlayModal: FC<{ closeModal?: () => void }> = ({ closeModal }) => {
  const [status, setStatus] = useState<PluginStatus | null>(null);

  useEffect(() => {
    setCaptureOverlayOpen(true);
    let alive = true;
    const poll = async () => {
      try {
        const s = await getStatus();
        if (alive) setStatus(s);
      } catch {
        // ignore
      }
    };
    poll();
    const id = window.setInterval(poll, 500);
    const onExit = () => {
      if (closeModal) closeModal();
    };
    addEventListener("flight_aux_exit_capture", onExit);
    return () => {
      alive = false;
      window.clearInterval(id);
      removeEventListener("flight_aux_exit_capture", onExit);
      setCaptureOverlayOpen(false);
    };
  }, [closeModal]);

  return (
    <Focusable
      onOKButton={() => {}}
      onCancelButton={() => {}}
      onMenuButton={() => {}}
      onSecondaryButton={() => {}}
      onOptionsButton={() => {}}
      style={{
        position: "fixed",
        inset: 0,
        backgroundColor: "rgba(9, 13, 20, 0.96)",
        color: "#e6edf3",
        display: "flex",
        flexDirection: "column",
        alignItems: "center",
        justifyContent: "center",
        zIndex: 9999,
        padding: "32px",
        textAlign: "center",
      }}
    >
      <FaGamepad size={44} style={{ color: "#1a9fff", marginBottom: "14px" }} />
      <div style={{ fontSize: "24px", fontWeight: 700, marginBottom: "8px" }}>
        Streaming Controls to PC
      </div>
      <div style={{ fontSize: "14px", color: "#9db0c4", marginBottom: "22px" }}>
        {status?.pc_connected
          ? `${status.pc_hostname || status.settings.pc_host} • ${status.tx_pps} Hz • ${
              status.pc_external_x360_suppressed
                ? "UDP-Only (No Duplicate 360)"
                : status.pc_vigem_plugged
                  ? `ViGEm Slot #${status.pc_vigem_serial}`
                  : "Waiting for ViGEm"
            }`
          : "Connecting to SteamControllerXInput PC..."}
      </div>
      <div style={{ fontSize: "13px", color: "#7f92a6", marginBottom: "26px" }}>
        Local Deck menu navigation is locked. Press <b>STEAM + •••</b> or tap below to exit.
      </div>
      <div
        onClick={() => closeModal && closeModal()}
        style={{
          padding: "14px 32px",
          borderRadius: "10px",
          backgroundColor: "#1a9fff",
          color: "#ffffff",
          fontSize: "16px",
          fontWeight: 600,
          cursor: "pointer",
        }}
      >
        Tap to Exit Capture
      </div>
    </Focusable>
  );
};

const Content: FC = () => {
  const [status, setStatus] = useState<PluginStatus | null>(null);
  const [discovered, setDiscovered] = useState<DiscoveredPc[]>([]);
  const [scanning, setScanning] = useState(false);
  const [pcHostDraft, setPcHostDraft] = useState("");
  const [selectedHostKey, setSelectedHostKey] = useState(CUSTOM_HOST_VALUE);
  const [hostMsg, setHostMsg] = useState("");
  const [hostInit, setHostInit] = useState(false);

  const refresh = async () => {
    try {
      const info = getRunningAppInfo();
      await setAppState(info.appId, info.appName, false);
      const s = await getStatus();
      setStatus(s);
      if (!hostInit) {
        const saved = s.settings.pc_host || "";
        setPcHostDraft(saved);
        if (saved) setSelectedHostKey(saved);
        setHostInit(true);
      }
    } catch {
      // ignore transient loader errors
    }
  };

  useEffect(() => {
    refresh();
    const id = window.setInterval(refresh, 1000);
    return () => window.clearInterval(id);
  }, [hostInit]);

  useEffect(() => {
    const onPairUpdate = (p: PairingInfo) => {
      if (p?.state === "unpaired_by_pc") {
        setHostMsg("PC unpaired this Deck — tap Pair & Connect to enter a new PIN.");
      }
    };
    addEventListener("flight_aux_pair_update", onPairUpdate);
    return () => removeEventListener("flight_aux_pair_update", onPairUpdate);
  }, []);

  if (!status) {
    return (
      <PanelSection title="Deck Flight Aux">
        <PanelSectionRow>
          <div>Connecting to backend...</div>
        </PanelSectionRow>
      </PanelSection>
    );
  }

  const s = status.settings;
  const p = status.profile;
  const appId = status.running_app_id;

  const patchSettings = async (patch: Partial<PluginSettings>) => {
    const next = await updateSettings(patch);
    setStatus(next);
  };

  const patchProfile = async (patch: Partial<AuxProfile>) => {
    const next = await updateProfile(appId, patch);
    setStatus(next);
  };

  // Merge saved hosts + discovered LAN PCs into a single dropdown
  const hostMap = new Map<string, { value: string; label: string; paired: boolean; hostname: string }>();
  for (const h of status.saved_hosts || []) {
    hostMap.set(h.host.toLowerCase(), {
      value: h.host,
      label: `${h.hostname} (${h.host}) ${h.paired ? "[Paired ✓]" : "[Unpaired]"}`,
      paired: h.paired,
      hostname: h.hostname,
    });
  }
  for (const d of discovered) {
    const k = d.ip.toLowerCase();
    const prev = hostMap.get(k);
    const isPaired = d.is_paired || Boolean(prev?.paired);
    hostMap.set(k, {
      value: d.ip,
      label: `${d.hostname} (${d.ip}) ${isPaired ? "[Paired ✓]" : "[New • PIN]"}`,
      paired: isPaired,
      hostname: d.hostname,
    });
  }
  const hostOptions = [
    ...Array.from(hostMap.values()).map((x) => ({ data: x.value, label: x.label })),
    { data: CUSTOM_HOST_VALUE, label: "Custom IP / Hostname..." },
  ];

  const effectiveHost = (selectedHostKey === CUSTOM_HOST_VALUE ? pcHostDraft : selectedHostKey).trim();
  const savedEntry = (status.saved_hosts || []).find((h) => h.host.toLowerCase() === effectiveHost.toLowerCase());
  const isSelectedPaired = Boolean(savedEntry?.paired);
  const isStreamingThisHost = s.stream_to_pc_enabled && s.pc_host.toLowerCase() === effectiveHost.toLowerCase();

  const onScanLan = async () => {
    setScanning(true);
    setHostMsg("");
    try {
      const res = await discoverPcs();
      const list = res.pcs || [];
      setDiscovered(list);
      if (list.length === 0) {
        setHostMsg("No PCs answered on UDP :41957 (you can enter IP manually).");
      } else if (list.length === 1 && !effectiveHost) {
        setSelectedHostKey(list[0].ip);
        setPcHostDraft(list[0].ip);
      } else {
        setHostMsg(`Found ${list.length} PC(s) on LAN.`);
      }
    } finally {
      setScanning(false);
    }
  };

  const onConnectOrPair = async () => {
    const target = effectiveHost;
    if (!target) {
      setHostMsg("Select a PC or enter an IP / hostname first.");
      return;
    }
    setHostMsg("");
    const res = await connectHost(target, s.pc_port || 41957);
    if (!res.ok) {
      setHostMsg(res.error || "Could not connect.");
      return;
    }
    if (res.status) setStatus(res.status);
    if (res.needs_pin && res.pairing) {
      showModal(<PinPairingModal host={target} port={s.pc_port || 41957} initial={res.pairing} />);
    }
  };

  const activeAxesSummary = status.uhid_plugged
    ? `LP(${status.axes[0] ?? 0},${status.axes[1] ?? 0}) RP(${status.axes[2] ?? 0},${status.axes[3] ?? 0})`
    : "Unplugged (UI Clean)";

  return (
    <>
      <PanelSection title="Status">
        <PanelSectionRow>
          <div style={{ fontSize: "12px", lineHeight: 1.45 }}>
            <div>
              <b>Neptune HID:</b>{" "}
              {status.hid_open ? `${status.hid_hz} Hz (${status.hid_path})` : "Waiting..."}
            </div>
            <div>
              <b>Local Flight Aux:</b>{" "}
              {status.uhid_plugged ? "Plugged (8 axes, 64 btns)" : "Unplugged (Hidden from UI)"}
            </div>
            <div>
              <b>Active Game:</b> {status.running_app_name || "None (SteamOS Home)"}
            </div>
            {status.streamer_active && (
              <div style={{ color: "#4cc38a", marginTop: "3px" }}>
                <b>{status.streamer_name} Active</b> — PC Xbox 360{" "}
                {s.pc_xinput_mode === "always_x360" ? "forced on" : "auto-suppressed (UDP-only)"}
              </div>
            )}
            {status.uhid_error && (
              <div style={{ color: "#ff7b72", marginTop: "3px" }}>{status.uhid_error}</div>
            )}
            <div style={{ color: "#8fa3b8", marginTop: "2px" }}>{activeAxesSummary}</div>
          </div>
        </PanelSectionRow>
      </PanelSection>

      <PanelSection title="PC Link (UDP :41957)">
        <PanelSectionRow>
          <DropdownItem
            label="Target PC Host"
            rgOptions={hostOptions}
            selectedOption={hostMap.has(selectedHostKey.toLowerCase()) ? selectedHostKey : CUSTOM_HOST_VALUE}
            onChange={(o) => {
              const val = String(o.data);
              setSelectedHostKey(val);
              if (val !== CUSTOM_HOST_VALUE) {
                setPcHostDraft(val);
                setHostMsg("");
              }
            }}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ButtonItem layout="below" onClick={onScanLan} disabled={scanning}>
            {scanning ? "Scanning LAN..." : "Scan LAN for PCs"}
          </ButtonItem>
        </PanelSectionRow>

        <PanelSectionRow>
          <TextField
            label="PC IP or Hostname"
            value={pcHostDraft}
            onChange={(e) => {
              setPcHostDraft(e.target.value);
              setSelectedHostKey(CUSTOM_HOST_VALUE);
            }}
          />
        </PanelSectionRow>

        {hostMsg && (
          <PanelSectionRow>
            <div style={{ fontSize: "12px", color: "#9db0c4" }}>{hostMsg}</div>
          </PanelSectionRow>
        )}

        <PanelSectionRow>
          {isStreamingThisHost ? (
            <ButtonItem
              layout="below"
              description={
                status.pc_connected
                  ? `${status.pc_hostname} • ${status.tx_pps} Hz • ${
                      status.pc_external_x360_suppressed
                        ? "Augmented UDP Only"
                        : status.pc_vigem_plugged
                          ? `Steam Deck (Xinput) #${status.pc_vigem_serial}`
                          : "Connected"
                    }`
                  : "Waiting for PC response..."
              }
              onClick={async () => {
                const next = await disconnectHost();
                setStatus(next);
              }}
            >
              Disconnect from {status.pc_hostname || effectiveHost}
            </ButtonItem>
          ) : (
            <ButtonItem
              layout="below"
              description={
                isSelectedPaired
                  ? "Already paired with this PC"
                  : "Shows a 4-digit PIN to enter in the PC system tray"
              }
              onClick={onConnectOrPair}
            >
              {isSelectedPaired ? `Connect to ${savedEntry?.hostname || effectiveHost}` : "Pair & Connect (Show PIN)"}
            </ButtonItem>
          )}
        </PanelSectionRow>

        {savedEntry && (
          <PanelSectionRow>
            <ButtonItem
              layout="below"
              onClick={async () => {
                const next = await forgetHost(savedEntry.host);
                setStatus(next);
                setHostMsg(`Forgot ${savedEntry.hostname}.`);
              }}
            >
              Forget / Unpair {savedEntry.hostname}
            </ButtonItem>
          </PanelSectionRow>
        )}

        <PanelSectionRow>
          <ToggleField
            label="Auto-Stream w/ Moonlight / Artemis"
            description="Auto-connect paired PC when a game stream launches"
            checked={s.auto_stream_with_moonlight}
            onChange={(v) => patchSettings({ auto_stream_with_moonlight: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <DropdownItem
            label="PC Xbox 360 Mode"
            rgOptions={XINPUT_MODE_OPTIONS}
            selectedOption={s.pc_xinput_mode}
            onChange={(o) =>
              patchSettings({
                pc_xinput_mode: o.data as "auto" | "udp_only" | "always_x360",
              })
            }
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ToggleField
            label="Send STEAM Button to PC"
            description="Off keeps the STEAM button strictly local on Deck"
            checked={s.stream_steam_button}
            onChange={(v) => patchSettings({ stream_steam_button: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ToggleField
            label="Send ••• (QAM) Button to PC"
            description="Off keeps the ••• button strictly local on Deck"
            checked={s.stream_qam_button}
            onChange={(v) => patchSettings({ stream_qam_button: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ButtonItem
            layout="below"
            disabled={status.streamer_active}
            description={
              status.streamer_active
                ? `${status.streamer_name} is running — local input lock disabled`
                : "Prevent button presses from navigating SteamOS menus"
            }
            onClick={() => showModal(<CaptureOverlayModal />)}
          >
            Lock Local Deck Inputs (Overlay)
          </ButtonItem>
        </PanelSectionRow>
      </PanelSection>

      <PanelSection title="Local Extra Joystick (/dev/uhid)">
        <PanelSectionRow>
          <ToggleField
            label="Enable Extra Flight Joystick"
            description="Adds 8 axes & 64 buttons alongside native Steam Input"
            checked={s.local_aux_enabled}
            onChange={(v) => patchSettings({ local_aux_enabled: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ToggleField
            label="Only Plug While In-Game"
            description="Keeps SteamOS Home/Library completely clean"
            checked={s.only_plug_in_game}
            onChange={(v) => patchSettings({ only_plug_in_game: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ToggleField
            label="Force Plug Now (Test)"
            checked={s.force_plug_test}
            onChange={(v) => patchSettings({ force_plug_test: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ToggleField
            label="Per-Game Profile"
            description={`Editing: ${
              status.active_profile_key === "default"
                ? "Default"
                : status.running_app_name || status.active_profile_key
            }`}
            checked={s.use_per_game_profile}
            onChange={(v) => patchSettings({ use_per_game_profile: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <DropdownItem
            label="Left Trackpad Mode"
            rgOptions={PAD_MODE_OPTIONS}
            selectedOption={p.left_pad_mode}
            onChange={(o) => patchProfile({ left_pad_mode: String(o.data) })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <SliderField
            label="Left Pad Sensitivity"
            min={0.2}
            max={3.0}
            step={0.1}
            value={p.left_pad_sensitivity}
            onChange={(v) => patchProfile({ left_pad_sensitivity: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ToggleField
            label="Invert Left Pad Y"
            checked={p.invert_ly}
            onChange={(v) => patchProfile({ invert_ly: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <DropdownItem
            label="Right Trackpad Mode"
            rgOptions={PAD_MODE_OPTIONS}
            selectedOption={p.right_pad_mode}
            onChange={(o) => patchProfile({ right_pad_mode: String(o.data) })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <SliderField
            label="Right Pad Sensitivity"
            min={0.2}
            max={3.0}
            step={0.1}
            value={p.right_pad_sensitivity}
            onChange={(v) => patchProfile({ right_pad_sensitivity: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ToggleField
            label="Invert Right Pad Y"
            checked={p.invert_ry}
            onChange={(v) => patchProfile({ invert_ry: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ToggleField
            label="Pad Click Resets Hold Axis"
            checked={p.pad_click_centers_relative}
            onChange={(v) => patchProfile({ pad_click_centers_relative: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ToggleField
            label="Pad Force Pressure Axes (Ry/Rz)"
            checked={p.pressure_axes_enabled}
            onChange={(v) => patchProfile({ pressure_axes_enabled: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <DropdownItem
            label="Aux Axes (Slider / Dial)"
            rgOptions={AUX_AXIS_OPTIONS}
            selectedOption={p.aux_axes_mode}
            onChange={(o) => patchProfile({ aux_axes_mode: String(o.data) })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ToggleField
            label="Back Grips → Buttons 1–4"
            description="L4, L5, R4, R5"
            checked={p.back_grips_enabled}
            onChange={(v) => patchProfile({ back_grips_enabled: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ToggleField
            label="Pad Click/Touch → Buttons 5–8"
            checked={p.pad_buttons_enabled}
            onChange={(v) => patchProfile({ pad_buttons_enabled: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ToggleField
            label="Force Detents → Buttons 9–12"
            description="Soft / Hard pressure clicks"
            checked={p.force_detents_enabled}
            onChange={(v) => patchProfile({ force_detents_enabled: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <DropdownItem
            label="Shift Layer Grip"
            rgOptions={SHIFT_GRIP_OPTIONS}
            selectedOption={p.shift_grip}
            onChange={(o) => patchProfile({ shift_grip: String(o.data) })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ButtonItem
            layout="below"
            onClick={async () => {
              const next = await resetProfile(appId);
              setStatus(next);
            }}
          >
            Reset Profile Defaults
          </ButtonItem>
        </PanelSectionRow>
      </PanelSection>

      <PanelSection title="Local Deck UDP Server (:41955)">
        <PanelSectionRow>
          <ToggleField
            label="Enable Local SCX UDP Server"
            description="Serve 54-byte SCR1 packets on port 41955"
            checked={s.local_udp_enabled}
            onChange={(v) => patchSettings({ local_udp_enabled: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ToggleField
            label="Expose UDP Server to LAN"
            description="Bind 0.0.0.0:41955 instead of 127.0.0.1"
            checked={s.expose_local_udp_lan}
            onChange={(v) => patchSettings({ expose_local_udp_lan: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ToggleField
            label="Enable Haptics Feedback"
            checked={s.enable_haptics}
            onChange={(v) => patchSettings({ enable_haptics: v })}
          />
        </PanelSectionRow>

        <PanelSectionRow>
          <ButtonItem layout="below" onClick={() => testHaptic(2)}>
            Test Haptic Pulse
          </ButtonItem>
        </PanelSectionRow>
      </PanelSection>
    </>
  );
};

export default definePlugin(() => ({
  name: "Deck Flight Aux",
  titleView: <div className={staticClasses.Title}>Deck Flight Aux</div>,
  content: <Content />,
  icon: <FaGamepad />,
  onDismount() {},
}));
