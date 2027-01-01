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
  showModal,
  staticClasses,
} from "@decky/ui";
import {
  addEventListener,
  callable,
  definePlugin,
  removeEventListener,
  useQuickAccessVisible,
} from "@decky/api";
import { FC, useEffect, useRef, useState } from "react";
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
  draft_pc_host?: string;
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
  auto_forwarding_active?: boolean;
  capture_open: boolean;
  device_id: string;
  device_name: string;
  saved_hosts: SavedHost[];
  discovered_pcs?: DiscoveredPc[];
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
const setAppState = callable<[string, string, boolean, boolean], boolean>("set_app_state");
const setCaptureOverlayOpen = callable<[boolean], boolean>("set_capture_overlay_open");
const discoverPcs = callable<[], { pcs: DiscoveredPc[]; status?: PluginStatus }>("discover_pcs");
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

const uiStore: {
  status: PluginStatus | null;
  discovered: DiscoveredPc[];
  pcHostDraft: string;
  selectedHostKey: string;
  hostMsg: string;
  initialized: boolean;
  mutationEpoch: number;
  lastAppId: string | null;
  lastAppName: string | null;
  lastRemotePlay: boolean | null;
  remotePlayActive: boolean;
  lockModalOpen: boolean;
  closeLockModal: (() => void) | null;
  inputsLocked: boolean;
} = {
  status: null,
  discovered: [],
  pcHostDraft: "",
  selectedHostKey: CUSTOM_HOST_VALUE,
  hostMsg: "",
  initialized: false,
  mutationEpoch: 0,
  lastAppId: null,
  lastAppName: null,
  lastRemotePlay: null,
  remotePlayActive: false,
  lockModalOpen: false,
  closeLockModal: null,
  inputsLocked: false,
};

function acquireDeckInputLock(): void {
  if (uiStore.inputsLocked) return;
  uiStore.inputsLocked = true;
  try {
    (Router as any)?.DisableHomeAndQuickAccessButtons?.();
  } catch {
    // ignore
  }
  try {
    (window as any).SteamClient?.Input?.StartControllerDeviceSupportFlow?.(2, 0, () => {});
  } catch {
    // ignore
  }
}

function releaseDeckInputLock(): void {
  if (!uiStore.inputsLocked) return;
  uiStore.inputsLocked = false;
  try {
    (window as any).SteamClient?.Input?.EndControllerDeviceSupportFlow?.();
  } catch {
    // ignore
  }
  try {
    (Router as any)?.EnableHomeAndQuickAccessButtons?.();
  } catch {
    // ignore
  }
}

function mergeDiscovered(prev: DiscoveredPc[], incoming: DiscoveredPc[]): DiscoveredPc[] {
  const map = new Map<string, DiscoveredPc>();
  for (const item of prev) {
    if (item && item.ip) map.set(item.ip.toLowerCase(), item);
  }
  for (const item of incoming) {
    if (item && item.ip) map.set(item.ip.toLowerCase(), item);
  }
  return Array.from(map.values());
}

async function syncRunningApp(): Promise<void> {
  const info = getRunningAppInfo();
  const rp = uiStore.remotePlayActive;
  if (
    info.appId === uiStore.lastAppId &&
    info.appName === uiStore.lastAppName &&
    rp === uiStore.lastRemotePlay
  ) {
    return;
  }
  uiStore.lastAppId = info.appId;
  uiStore.lastAppName = info.appName;
  uiStore.lastRemotePlay = rp;
  try {
    await setAppState(info.appId, info.appName, false, rp);
  } catch {
    // ignore transient loader errors
  }
}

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
    addEventListener("dnc_pair_update", onPairUpdate);
    const id = window.setInterval(poll, 500);
    return () => {
      alive = false;
      window.clearInterval(id);
      removeEventListener("dnc_pair_update", onPairUpdate);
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

const FullControllerLockModal: FC<{ closeModal?: () => void }> = ({ closeModal }) => {
  const [status, setStatus] = useState<PluginStatus | null>(() => uiStore.status);
  const disconnectingRef = useRef(false);

  const onTouchDisconnect = async () => {
    if (disconnectingRef.current) return;
    disconnectingRef.current = true;
    ++uiStore.mutationEpoch;
    releaseDeckInputLock();
    if (uiStore.status) {
      uiStore.status = {
        ...uiStore.status,
        settings: { ...uiStore.status.settings, stream_to_pc_enabled: false },
      };
    }
    try {
      const next = await disconnectHost();
      if (next && typeof next === "object" && next.settings && next.profile) {
        uiStore.status = next;
      }
    } catch {
      // ignore
    }
    if (closeModal) closeModal();
  };

  useEffect(() => {
    uiStore.lockModalOpen = true;
    uiStore.closeLockModal = () => {
      if (closeModal) closeModal();
    };
    acquireDeckInputLock();
    setCaptureOverlayOpen(true).catch(() => {});

    let alive = true;
    const poll = async () => {
      try {
        const s = await getStatus();
        if (!alive) return;
        if (s && typeof s === "object" && s.settings && s.profile) {
          setStatus(s);
          uiStore.status = s;
          if (!s.settings.stream_to_pc_enabled) {
            releaseDeckInputLock();
            if (closeModal) closeModal();
          }
        }
      } catch {
        // ignore
      }
    };
    poll();
    const id = window.setInterval(poll, 500);
    const onExit = () => {
      releaseDeckInputLock();
      if (uiStore.status) {
        uiStore.status = {
          ...uiStore.status,
          settings: { ...uiStore.status.settings, stream_to_pc_enabled: false },
        };
      }
      if (closeModal) closeModal();
    };
    addEventListener("dnc_exit_capture", onExit);
    return () => {
      alive = false;
      window.clearInterval(id);
      removeEventListener("dnc_exit_capture", onExit);
      uiStore.lockModalOpen = false;
      uiStore.closeLockModal = null;
      setCaptureOverlayOpen(false).catch(() => {});
      if (!uiStore.status?.settings?.stream_to_pc_enabled) {
        releaseDeckInputLock();
      }
    };
  }, [closeModal]);

  const swallowButton = (e: any) => {
    e?.preventDefault?.();
    e?.stopPropagation?.();
  };

  return (
    <Focusable
      autoFocus={true}
      noFocusRing={true}
      onButtonDown={swallowButton}
      onButtonUp={swallowButton}
      onOKButton={() => true}
      onCancelButton={() => true}
      onMenuButton={() => true}
      onSecondaryButton={() => true}
      onOptionsButton={() => true}
      onGamepadDirection={() => true}
      {...({
        onMoveUp: () => true,
        onMoveDown: () => true,
        onMoveLeft: () => true,
        onMoveRight: () => true,
      } as any)}
      onOKActionDescription={null}
      onCancelActionDescription={null}
      style={{
        position: "fixed",
        inset: 0,
        backgroundColor: "rgba(9, 13, 20, 0.97)",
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
      <FaGamepad size={48} style={{ color: "#1a9fff", marginBottom: "14px" }} />
      <div style={{ fontSize: "24px", fontWeight: 700, marginBottom: "8px" }}>
        Connected — Full PC Controller Mode
      </div>
      <div style={{ fontSize: "14px", color: "#9db0c4", marginBottom: "12px" }}>
        {status?.pc_connected
          ? `${status.pc_hostname || status.settings.pc_host} • ${status.tx_pps} Hz • ${
              status.pc_external_x360_suppressed
                ? "Augmented UDP Only"
                : status.pc_vigem_plugged
                  ? `ViGEm Slot #${status.pc_vigem_serial}`
                  : "Full Controller Active"
            }`
          : `Connecting to ${status?.settings?.pc_host || "PC"}...`}
      </div>
      <div style={{ fontSize: "13px", color: "#b6c5d6", marginBottom: "28px", maxWidth: "460px" }}>
        All Steam Deck buttons are locked locally and sent only to your PC.
      </div>
      <div
        onTouchEnd={(e) => {
          e.preventDefault();
          e.stopPropagation();
          onTouchDisconnect();
        }}
        onClick={(e) => {
          e.preventDefault();
          e.stopPropagation();
          onTouchDisconnect();
        }}
        style={{
          display: "flex",
          alignItems: "center",
          gap: "16px",
          padding: "16px 26px",
          borderRadius: "999px",
          backgroundColor: "#142234",
          border: "2px solid #1a9fff",
          cursor: "pointer",
          marginBottom: "22px",
          userSelect: "none",
        }}
      >
        <div
          style={{
            width: "54px",
            height: "30px",
            borderRadius: "15px",
            backgroundColor: "#1a9fff",
            position: "relative",
          }}
        >
          <div
            style={{
              width: "24px",
              height: "24px",
              borderRadius: "50%",
              backgroundColor: "#ffffff",
              position: "absolute",
              top: "3px",
              right: "3px",
            }}
          />
        </div>
        <span style={{ fontSize: "17px", fontWeight: 700, color: "#ffffff" }}>
          Connect: ON (Tap to Disconnect)
        </span>
      </div>
      <div style={{ fontSize: "13px", color: "#7f92a6" }}>
        Press <b>STEAM + •••</b> together or tap the switch above on the touchscreen to disconnect.
      </div>
    </Focusable>
  );
};

const Content: FC = () => {
  const isQamVisible = typeof useQuickAccessVisible === "function" ? useQuickAccessVisible() : true;
  const [status, setStatus] = useState<PluginStatus | null>(() => uiStore.status);
  const [discovered, setDiscovered] = useState<DiscoveredPc[]>(() => uiStore.discovered);
  const [scanning, setScanning] = useState(false);
  const [pcHostDraft, setPcHostDraft] = useState<string>(() => uiStore.pcHostDraft);
  const [selectedHostKey, setSelectedHostKey] = useState<string>(() => uiStore.selectedHostKey);
  const [hostMsg, setHostMsg] = useState<string>(() => uiStore.hostMsg);
  const draftTimerRef = useRef<number | null>(null);

  const commitStatus = (next: PluginStatus | null) => {
    uiStore.status = next;
    setStatus(next);
  };
  const commitDiscovered = (next: DiscoveredPc[]) => {
    uiStore.discovered = next;
    setDiscovered(next);
  };
  const commitPcHostDraft = (next: string) => {
    uiStore.pcHostDraft = next;
    setPcHostDraft(next);
  };
  const commitSelectedHostKey = (next: string) => {
    uiStore.selectedHostKey = next;
    setSelectedHostKey(next);
  };
  const commitHostMsg = (next: string) => {
    uiStore.hostMsg = next;
    setHostMsg(next);
  };

  const applyStatusFromBackend = (next: PluginStatus | null | undefined) => {
    if (!next || typeof next !== "object" || !next.settings || !next.profile) return;
    commitStatus(next);
    if (Array.isArray(next.discovered_pcs) && next.discovered_pcs.length > 0) {
      commitDiscovered(mergeDiscovered(uiStore.discovered, next.discovered_pcs));
    }
    if (!uiStore.initialized) {
      const saved = (next.settings.draft_pc_host || next.settings.pc_host || "").trim();
      commitPcHostDraft(saved);
      commitSelectedHostKey(saved || CUSTOM_HOST_VALUE);
      uiStore.initialized = true;
    }
    if (next.settings.stream_to_pc_enabled) {
      acquireDeckInputLock();
      if (!uiStore.lockModalOpen) {
        showModal(<FullControllerLockModal />);
      }
    } else {
      releaseDeckInputLock();
      if (uiStore.lockModalOpen && uiStore.closeLockModal) {
        uiStore.closeLockModal();
      }
    }
  };

  const refresh = async () => {
    const epoch = uiStore.mutationEpoch;
    try {
      await syncRunningApp();
      const s = await getStatus();
      if (uiStore.mutationEpoch === epoch) {
        applyStatusFromBackend(s);
      }
    } catch {
      // ignore transient loader errors
    }
  };

  useEffect(() => {
    if (isQamVisible) {
      refresh();
      const id = window.setInterval(refresh, 1000);
      return () => window.clearInterval(id);
    } else {
      syncRunningApp();
      const id = window.setInterval(syncRunningApp, 2500);
      return () => window.clearInterval(id);
    }
  }, [isQamVisible]);

  useEffect(() => {
    return () => {
      if (draftTimerRef.current !== null) {
        window.clearTimeout(draftTimerRef.current);
        draftTimerRef.current = null;
      }
    };
  }, []);

  useEffect(() => {
    const onPairUpdate = (p: PairingInfo) => {
      if (p?.state === "unpaired_by_pc") {
        commitHostMsg("PC unpaired this Deck — toggle Connect to enter a new PIN.");
      } else if (p?.state === "paired") {
        refresh();
      }
    };
    addEventListener("dnc_pair_update", onPairUpdate);
    return () => removeEventListener("dnc_pair_update", onPairUpdate);
  }, []);

  if (!status) {
    return (
      <PanelSection title="DeckyNetController">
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
    const epoch = ++uiStore.mutationEpoch;
    if (uiStore.status) {
      commitStatus({
        ...uiStore.status,
        settings: { ...uiStore.status.settings, ...patch },
      });
    }
    try {
      const next = await updateSettings(patch);
      if (uiStore.mutationEpoch === epoch) {
        applyStatusFromBackend(next);
      }
    } catch {
      // ignore transient errors; next poll reconciles
    }
  };

  const patchProfile = async (patch: Partial<AuxProfile>) => {
    const epoch = ++uiStore.mutationEpoch;
    if (uiStore.status) {
      commitStatus({
        ...uiStore.status,
        profile: { ...uiStore.status.profile, ...patch },
      });
    }
    try {
      const next = await updateProfile(appId, patch);
      if (uiStore.mutationEpoch === epoch) {
        applyStatusFromBackend(next);
      }
    } catch {
      // ignore transient errors; next poll reconciles
    }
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

  const matchedHostOption = hostMap.get(selectedHostKey.toLowerCase());
  const effectiveHost = (selectedHostKey === CUSTOM_HOST_VALUE ? pcHostDraft : selectedHostKey).trim();
  const savedEntry = (status.saved_hosts || []).find((h) => h.host.toLowerCase() === effectiveHost.toLowerCase());
  const isSelectedPaired = Boolean(savedEntry?.paired);

  const onScanLan = async () => {
    setScanning(true);
    commitHostMsg("");
    try {
      const res = await discoverPcs();
      const list = res.pcs || [];
      commitDiscovered(list);
      if (res.status) {
        applyStatusFromBackend(res.status);
      }
      if (list.length === 0) {
        commitHostMsg("No PCs answered on UDP :41957 (you can enter IP manually).");
      } else if (list.length === 1 && !effectiveHost) {
        commitSelectedHostKey(list[0].ip);
        commitPcHostDraft(list[0].ip);
        patchSettings(
          s.stream_to_pc_enabled
            ? { draft_pc_host: list[0].ip }
            : { draft_pc_host: list[0].ip, pc_host: list[0].ip },
        );
      } else {
        commitHostMsg(`Found ${list.length} PC(s) on LAN.`);
      }
    } finally {
      setScanning(false);
    }
  };

  const onToggleConnect = async (wantConnect: boolean) => {
    if (wantConnect) {
      const target = effectiveHost;
      if (!target) {
        commitHostMsg("Select a PC or enter an IP / hostname first.");
        return;
      }
      commitHostMsg("");
      const epoch = ++uiStore.mutationEpoch;
      const res = await connectHost(target, s.pc_port || 41957);
      if (!res.ok) {
        commitHostMsg(res.error || "Could not connect.");
        return;
      }
      if (res.status && uiStore.mutationEpoch === epoch) {
        applyStatusFromBackend(res.status);
      }
      if (res.needs_pin && res.pairing) {
        showModal(<PinPairingModal host={target} port={s.pc_port || 41957} initial={res.pairing} />);
      }
    } else {
      const epoch = ++uiStore.mutationEpoch;
      releaseDeckInputLock();
      const next = await disconnectHost();
      if (uiStore.mutationEpoch === epoch) {
        applyStatusFromBackend(next);
      }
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
              <b>Local Aux HID:</b>{" "}
              {status.uhid_plugged ? "Plugged (8 axes, 64 btns)" : "Unplugged (Hidden from UI)"}
            </div>
            <div>
              <b>Active Game:</b> {status.running_app_name || "None (SteamOS Home)"}
            </div>
            {s.stream_to_pc_enabled && (
              <div style={{ color: "#1a9fff", marginTop: "3px" }}>
                <b>Full PC Controller Active</b> — Local Deck buttons locked (STEAM + ••• or touch to exit)
              </div>
            )}
            {!s.stream_to_pc_enabled && status.streamer_active && (
              <div style={{ color: "#4cc38a", marginTop: "3px" }}>
                <b>{status.streamer_name} Active</b> —{" "}
                {status.auto_forwarding_active
                  ? "Forwarding Extra UDP Only"
                  : s.auto_stream_with_moonlight
                    ? "Waiting for paired PC"
                    : "Auto-forward disabled"}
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
            selectedOption={matchedHostOption ? matchedHostOption.value : CUSTOM_HOST_VALUE}
            onChange={(o) => {
              const val = String(o.data);
              commitSelectedHostKey(val);
              if (val !== CUSTOM_HOST_VALUE) {
                if (draftTimerRef.current !== null) {
                  window.clearTimeout(draftTimerRef.current);
                  draftTimerRef.current = null;
                }
                commitPcHostDraft(val);
                commitHostMsg("");
                patchSettings(s.stream_to_pc_enabled ? { draft_pc_host: val } : { draft_pc_host: val, pc_host: val });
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
              const val = e.target.value;
              commitPcHostDraft(val);
              commitSelectedHostKey(CUSTOM_HOST_VALUE);
              if (draftTimerRef.current !== null) {
                window.clearTimeout(draftTimerRef.current);
              }
              draftTimerRef.current = window.setTimeout(() => {
                draftTimerRef.current = null;
                const trimmed = val.trim();
                const streaming = Boolean(uiStore.status?.settings?.stream_to_pc_enabled);
                patchSettings(streaming ? { draft_pc_host: trimmed } : { draft_pc_host: trimmed, pc_host: trimmed });
              }, 350);
            }}
          />
        </PanelSectionRow>

        {hostMsg && (
          <PanelSectionRow>
            <div style={{ fontSize: "12px", color: "#9db0c4" }}>{hostMsg}</div>
          </PanelSectionRow>
        )}

        <PanelSectionRow>
          <ToggleField
            label="Connect (Full PC Controller)"
            description={
              s.stream_to_pc_enabled
                ? status.pc_connected
                  ? `Connected to ${status.pc_hostname || s.pc_host} (${status.tx_pps} Hz) • STEAM + ••• or touch to disconnect`
                  : `Connecting to ${s.pc_host}... • STEAM + ••• or touch to disconnect`
                : status.auto_forwarding_active
                  ? `Auto-forwarding extras to ${status.pc_hostname || s.pc_host} (${status.streamer_name} handles XInput)`
                  : isSelectedPaired
                    ? `Locks local Deck buttons & emulates full controller on ${savedEntry?.hostname || effectiveHost}`
                    : "First connect shows a 4-digit PIN to enter in the PC system tray"
            }
            checked={Boolean(s.stream_to_pc_enabled)}
            onChange={onToggleConnect}
          />
        </PanelSectionRow>

        {savedEntry && !s.stream_to_pc_enabled && (
          <PanelSectionRow>
            <ButtonItem
              layout="below"
              onClick={async () => {
                const epoch = ++uiStore.mutationEpoch;
                const next = await forgetHost(savedEntry.host);
                if (uiStore.mutationEpoch === epoch) {
                  applyStatusFromBackend(next);
                }
                commitHostMsg(`Forgot ${savedEntry.hostname}.`);
              }}
            >
              Forget / Unpair {savedEntry.hostname}
            </ButtonItem>
          </PanelSectionRow>
        )}

        <PanelSectionRow>
          <ToggleField
            label="Auto-Forward Extras (Steam Play / Moonlight)"
            description="Forwards extra UDP axes/buttons automatically while streaming app handles XInput"
            checked={s.auto_stream_with_moonlight}
            onChange={(v) => patchSettings({ auto_stream_with_moonlight: v })}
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
              const epoch = ++uiStore.mutationEpoch;
              const next = await resetProfile(appId);
              if (uiStore.mutationEpoch === epoch) {
                applyStatusFromBackend(next);
              }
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

export default definePlugin(() => {
  const unregs: Array<{ unregister?: () => void } | undefined> = [];
  try {
    const streaming = (window as any).SteamClient?.Streaming;
    if (streaming?.RegisterForStreamingClientStarted) {
      unregs.push(
        streaming.RegisterForStreamingClientStarted(() => {
          uiStore.remotePlayActive = true;
          syncRunningApp();
        }),
      );
    }
    if (streaming?.RegisterForStreamingClientFinished) {
      unregs.push(
        streaming.RegisterForStreamingClientFinished(() => {
          uiStore.remotePlayActive = false;
          syncRunningApp();
        }),
      );
    }
  } catch {
    // ignore outside SteamOS GamepadUI
  }
  return {
    name: "DeckyNetController",
    titleView: <div className={staticClasses.Title}>DeckyNetController</div>,
    alwaysRender: true,
    content: <Content />,
    icon: <FaGamepad />,
    onDismount() {
      releaseDeckInputLock();
      for (const h of unregs) {
        try {
          h?.unregister?.();
        } catch {
          // ignore
        }
      }
    },
  };
});
