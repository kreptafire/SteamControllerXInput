using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace SCXInputBridge
{
    internal sealed class PairedDeckInfo
    {
        public uint DeviceId;
        public byte[] PairKey; // 32 bytes
        public string DeviceName;
        public string LastIp;
        public long PairedUtcUnix;
        public uint LastAcceptedSeq32;
        public bool HasSeq;
        public HMACSHA256 CachedHmac;
        public readonly object HmacLock = new object();
    }

    internal sealed class PendingPairSnapshot
    {
        public bool HasPending;
        public uint DeviceId;
        public string DeviceName;
        public string RemoteIp;
        public int SecondsLeft;
        public string StatusMessage;
        public int LastResult; // 0=waiting, 1=verifying, 2=wrong_pin, 3=paired
        public int AttemptsRemaining;
        public string PairedName;
    }

    internal sealed class DeckPairingManager
    {
        public const uint MagicPairReq = 0x53434450;     // "SCDP" (312 bytes)
        public const uint MagicPairAccept = 0x53434441;  // "SCDA" (344 bytes)
        public const uint MagicPairConfirm = 0x53434443; // "SCDC" (52 bytes)
        public const uint MagicPairReject = 0x53434452;  // "SCDR" (24 bytes)
        public const uint MagicUnpaired = 0x53434455;    // "SCDU" (12 bytes)

        public const byte ReplyFlagPinRequired = 0x01;
        public const byte ReplyFlagExternalX360Suppressed = 0x02;
        public const byte ReplyFlagIsPaired = 0x04;
        public const byte ReplyFlagWantRawNeptune = 0x08;
        public const byte ReplyFlagExternalX360Present = 0x10;
        public const byte ReplyFlagStreamActive = 0x20;

        public const uint UnpairedReasonNotPaired = 1;
        public const uint UnpairedReasonInvalidMac = 2;

        private const int DhBytes = 256;
        private const int PairTtlSec = 120;

        private const string DhPrimeHex =
            "FFFFFFFFFFFFFFFFC90FDAA22168C234C4C6628B80DC1CD1" +
            "29024E088A67CC74020BBEA63B139B22514A08798E3404DD" +
            "EF9519B3CD3A431B302B0A6DF25F14374FE1356D6D51C245" +
            "E485B576625E7EC6F44C42E9A637ED6B0BFF5CB6F406B7ED" +
            "EE386BFB5A899FA5AE9F24117C4B1FE649286651ECE45B3D" +
            "C2007CB8A163BF0598DA48361C55D39A69163FA8FD24CF5F" +
            "83655D23DCA3AD961C62F356208552BB9ED529077096966D" +
            "670C354E4ABC9804F1746C08CA18217C32905E462E36CE3B" +
            "E39E772C180E86039B2783A2EC07A28FB5C55DF06F4C52C9" +
            "DE2BCBF6955817183995497CEA956AE515D2261898FA0510" +
            "15728E5A8AACAA68FFFFFFFFFFFFFFFF";

        private static readonly BigInteger DhP = ParseBigHexUnsigned(DhPrimeHex);
        private static readonly BigInteger DhG = new BigInteger(2);
        private static readonly BigInteger DhPMinus1 = DhP - BigInteger.One;

        private sealed class PendingSession
        {
            public byte[] SessionId; // 16 bytes
            public uint DeviceId;
            public string DeviceName;
            public IPEndPoint RemoteEp;
            public byte[] DeckPubLe; // 256 bytes
            public DateTime ExpiresUtc;
            public byte[] CandidatePairKey; // 32 bytes when waiting for SCDC
            public string StatusMessage;
            public int LastResult; // 0=waiting, 1=verifying, 2=wrong_pin, 3=paired
            public int AttemptsRemaining;
        }

        private readonly object _lock = new object();
        private readonly string _storePath;
        private readonly Dictionary<uint, PairedDeckInfo> _paired = new Dictionary<uint, PairedDeckInfo>();
        private readonly Dictionary<uint, PendingSession> _pending = new Dictionary<uint, PendingSession>();
        private readonly Dictionary<string, DateTime> _lastScduSent = new Dictionary<string, DateTime>();
        private string _lastPairedName = "";
        private DateTime _lastPairedAtUtc = DateTime.MinValue;

        public DeckPairingManager()
        {
            string appData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SteamControllerXInput");
            try { Directory.CreateDirectory(appData); } catch { }
            _storePath = Path.Combine(appData, "paired_decks.ini");
            Load();
        }

        private static BigInteger ParseBigHexUnsigned(string hex)
        {
            int len = hex.Length / 2;
            byte[] le = new byte[len + 1];
            for (int i = 0; i < len; i++)
            {
                string pair = hex.Substring(hex.Length - 2 - (i * 2), 2);
                le[i] = byte.Parse(pair, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }
            le[len] = 0;
            return new BigInteger(le);
        }

        private static BigInteger BigFromUnsignedLe(byte[] buf, int offset, int count)
        {
            byte[] tmp = new byte[count + 1];
            Buffer.BlockCopy(buf, offset, tmp, 0, count);
            tmp[count] = 0;
            return new BigInteger(tmp);
        }

        private static byte[] BigToUnsignedLe256(BigInteger val)
        {
            byte[] raw = val.ToByteArray();
            byte[] outBuf = new byte[DhBytes];
            int copy = Math.Min(DhBytes, raw.Length);
            Buffer.BlockCopy(raw, 0, outBuf, 0, copy);
            return outBuf;
        }

        private static byte[] Concat(params byte[][] parts)
        {
            int total = 0;
            for (int i = 0; i < parts.Length; i++) total += parts[i].Length;
            byte[] res = new byte[total];
            int pos = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                Buffer.BlockCopy(parts[i], 0, res, pos, parts[i].Length);
                pos += parts[i].Length;
            }
            return res;
        }

        private static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= (a[i] ^ b[i]);
            return diff == 0;
        }

        private static string BytesToHex(byte[] data)
        {
            char[] c = new char[data.Length * 2];
            const string hex = "0123456789abcdef";
            for (int i = 0; i < data.Length; i++)
            {
                c[i * 2] = hex[data[i] >> 4];
                c[i * 2 + 1] = hex[data[i] & 0x0F];
            }
            return new string(c);
        }

        private static byte[] HexToBytes(string hex)
        {
            if (string.IsNullOrEmpty(hex) || (hex.Length % 2) != 0) return null;
            byte[] res = new byte[hex.Length / 2];
            for (int i = 0; i < res.Length; i++)
            {
                byte b;
                if (!byte.TryParse(hex.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b))
                    return null;
                res[i] = b;
            }
            return res;
        }

        private static byte[] ComputeHmacSha256(byte[] key, byte[] data, int offset, int count)
        {
            using (HMACSHA256 hm = new HMACSHA256(key))
                return hm.ComputeHash(data, offset, count);
        }

        private static byte[] ComputeSha256(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
                return sha.ComputeHash(data);
        }

        private static string SanitizeField(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace('|', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private static long UnixNow()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        public void Load()
        {
            lock (_lock)
            {
                _paired.Clear();
                if (!File.Exists(_storePath)) return;
                try
                {
                    string[] lines = File.ReadAllLines(_storePath, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string ln = lines[i].Trim();
                        if (ln.Length == 0 || ln.StartsWith("#")) continue;
                        string[] parts = ln.Split('|');
                        if (parts.Length < 4) continue;
                        uint devId;
                        if (!uint.TryParse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out devId) || devId == 0)
                            continue;
                        byte[] key = HexToBytes(parts[1]);
                        if (key == null || key.Length != 32) continue;
                        long utc = 0;
                        if (parts.Length >= 5) long.TryParse(parts[4], out utc);
                        _paired[devId] = new PairedDeckInfo
                        {
                            DeviceId = devId,
                            PairKey = key,
                            DeviceName = parts[2],
                            LastIp = parts[3],
                            PairedUtcUnix = utc
                        };
                    }
                }
                catch { }
            }
        }

        private void SaveLocked()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# SteamControllerXInput paired Steam Decks (deviceIdHex|pairKeyHex|deviceName|lastIp|pairedUtc)");
                foreach (KeyValuePair<uint, PairedDeckInfo> kv in _paired)
                {
                    PairedDeckInfo p = kv.Value;
                    sb.Append(p.DeviceId.ToString("x8")).Append('|')
                      .Append(BytesToHex(p.PairKey)).Append('|')
                      .Append(SanitizeField(p.DeviceName)).Append('|')
                      .Append(SanitizeField(p.LastIp)).Append('|')
                      .Append(p.PairedUtcUnix.ToString(CultureInfo.InvariantCulture))
                      .AppendLine();
                }
                string tmp = _storePath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                if (File.Exists(_storePath)) File.Delete(_storePath);
                File.Move(tmp, _storePath);
            }
            catch { }
        }

        private void PruneExpiredLocked()
        {
            DateTime now = DateTime.UtcNow;
            List<uint> drop = null;
            foreach (KeyValuePair<uint, PendingSession> kv in _pending)
            {
                if (now >= kv.Value.ExpiresUtc)
                {
                    if (drop == null) drop = new List<uint>();
                    drop.Add(kv.Key);
                }
            }
            if (drop != null)
            {
                for (int i = 0; i < drop.Count; i++) _pending.Remove(drop[i]);
            }
        }

        public bool IsPaired(uint deviceId)
        {
            lock (_lock) return _paired.ContainsKey(deviceId);
        }

        public bool HasPendingRequest(out string deckName)
        {
            lock (_lock)
            {
                PruneExpiredLocked();
                foreach (KeyValuePair<uint, PendingSession> kv in _pending)
                {
                    deckName = kv.Value.DeviceName;
                    return true;
                }
                deckName = "";
                return false;
            }
        }

        public PendingPairSnapshot GetPendingSnapshot()
        {
            lock (_lock)
            {
                PruneExpiredLocked();
                PendingPairSnapshot snap = new PendingPairSnapshot();
                PendingSession first = null;
                foreach (KeyValuePair<uint, PendingSession> kv in _pending)
                {
                    first = kv.Value;
                    break;
                }
                if (first != null)
                {
                    snap.HasPending = true;
                    snap.DeviceId = first.DeviceId;
                    snap.DeviceName = first.DeviceName;
                    snap.RemoteIp = first.RemoteEp != null ? first.RemoteEp.Address.ToString() : "";
                    snap.SecondsLeft = Math.Max(0, (int)Math.Ceiling((first.ExpiresUtc - DateTime.UtcNow).TotalSeconds));
                    snap.StatusMessage = first.StatusMessage ?? "";
                    snap.LastResult = first.LastResult;
                    snap.AttemptsRemaining = first.AttemptsRemaining;
                }
                else if (_lastPairedAtUtc != DateTime.MinValue && (DateTime.UtcNow - _lastPairedAtUtc).TotalSeconds < 6.0)
                {
                    snap.LastResult = 3;
                    snap.PairedName = _lastPairedName;
                    snap.StatusMessage = "Paired with " + _lastPairedName + "!";
                }
                return snap;
            }
        }

        public PairedDeckInfo[] ListPaired()
        {
            lock (_lock)
            {
                List<PairedDeckInfo> list = new List<PairedDeckInfo>(_paired.Count);
                foreach (KeyValuePair<uint, PairedDeckInfo> kv in _paired)
                {
                    PairedDeckInfo p = kv.Value;
                    list.Add(new PairedDeckInfo
                    {
                        DeviceId = p.DeviceId,
                        DeviceName = p.DeviceName,
                        LastIp = p.LastIp,
                        PairedUtcUnix = p.PairedUtcUnix
                    });
                }
                return list.ToArray();
            }
        }

        public bool Unpair(uint deviceId)
        {
            lock (_lock)
            {
                if (_paired.Remove(deviceId))
                {
                    SaveLocked();
                    return true;
                }
                return false;
            }
        }

        public bool ShouldSendUnpaired(IPEndPoint remoteEp)
        {
            string key = remoteEp.Address.ToString() + ":" + remoteEp.Port.ToString(CultureInfo.InvariantCulture);
            DateTime now = DateTime.UtcNow;
            lock (_lock)
            {
                DateTime last;
                if (_lastScduSent.TryGetValue(key, out last) && (now - last).TotalSeconds < 1.0)
                    return false;
                _lastScduSent[key] = now;
                return true;
            }
        }

        public static byte[] BuildUnpairedPacket(uint deviceId, uint reason)
        {
            byte[] buf = new byte[12];
            Buffer.BlockCopy(BitConverter.GetBytes(MagicUnpaired), 0, buf, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(deviceId), 0, buf, 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(reason), 0, buf, 8, 4);
            return buf;
        }

        public bool HandlePairRequest(byte[] data, int len, IPEndPoint remoteEp, out bool isNewSession, out string deckName)
        {
            isNewSession = false;
            deckName = "";
            if (len < 312) return false;

            byte[] sessId = new byte[16];
            Buffer.BlockCopy(data, 4, sessId, 0, 16);
            uint devId = BitConverter.ToUInt32(data, 20);
            if (devId == 0) return false;
            string name = Encoding.UTF8.GetString(data, 24, 32).TrimEnd('\0').Trim();
            if (string.IsNullOrEmpty(name)) name = "SteamDeck-" + devId.ToString("X4");
            byte[] deckPub = new byte[DhBytes];
            Buffer.BlockCopy(data, 56, deckPub, 0, DhBytes);

            BigInteger pubVal = BigFromUnsignedLe(deckPub, 0, DhBytes);
            if (pubVal <= BigInteger.One || pubVal >= DhPMinus1) return false;

            IPEndPoint epCopy = new IPEndPoint(remoteEp.Address, remoteEp.Port);
            lock (_lock)
            {
                PruneExpiredLocked();
                PendingSession existing;
                if (_pending.TryGetValue(devId, out existing) && FixedTimeEquals(existing.SessionId, sessId))
                {
                    existing.RemoteEp = epCopy;
                    existing.DeviceName = name;
                    existing.ExpiresUtc = DateTime.UtcNow.AddSeconds(PairTtlSec);
                    deckName = name;
                    return true;
                }

                _pending[devId] = new PendingSession
                {
                    SessionId = sessId,
                    DeviceId = devId,
                    DeviceName = name,
                    RemoteEp = epCopy,
                    DeckPubLe = deckPub,
                    ExpiresUtc = DateTime.UtcNow.AddSeconds(PairTtlSec),
                    StatusMessage = "Enter the 4-digit PIN shown on " + name + ".",
                    LastResult = 0,
                    AttemptsRemaining = 3
                };
                isNewSession = true;
                deckName = name;
                return true;
            }
        }

        public bool BeginSubmitPin(uint deviceIdOrZero, string pin4, Action<IPEndPoint, byte[]> sendUdp, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(pin4) || pin4.Length != 4)
            {
                error = "Please enter a 4-digit PIN.";
                return false;
            }
            for (int i = 0; i < 4; i++)
            {
                if (pin4[i] < '0' || pin4[i] > '9')
                {
                    error = "PIN must contain 4 digits (0-9).";
                    return false;
                }
            }

            PendingSession ps = null;
            byte[] sessIdCopy;
            byte[] deckPubCopy;
            uint devId;
            IPEndPoint targetEp;

            lock (_lock)
            {
                PruneExpiredLocked();
                if (deviceIdOrZero != 0)
                {
                    _pending.TryGetValue(deviceIdOrZero, out ps);
                }
                else
                {
                    foreach (KeyValuePair<uint, PendingSession> kv in _pending)
                    {
                        ps = kv.Value;
                        break;
                    }
                }
                if (ps == null)
                {
                    error = "No active Steam Deck pairing request found.";
                    return false;
                }
                sessIdCopy = new byte[16];
                Buffer.BlockCopy(ps.SessionId, 0, sessIdCopy, 0, 16);
                deckPubCopy = new byte[DhBytes];
                Buffer.BlockCopy(ps.DeckPubLe, 0, deckPubCopy, 0, DhBytes);
                devId = ps.DeviceId;
                targetEp = ps.RemoteEp;
                ps.LastResult = 1;
                ps.StatusMessage = "Verifying PIN with " + ps.DeviceName + "...";
            }

            // Ephemeral 2048-bit DH computation outside lock
            byte[] privBytes = new byte[33];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                byte[] r = new byte[32];
                rng.GetBytes(r);
                r[0] |= 1;
                Buffer.BlockCopy(r, 0, privBytes, 0, 32);
                privBytes[32] = 0;
            }
            BigInteger priv = new BigInteger(privBytes);
            BigInteger pcPub = BigInteger.ModPow(DhG, priv, DhP);
            byte[] pcPubLe = BigToUnsignedLe256(pcPub);

            BigInteger deckPub = BigFromUnsignedLe(deckPubCopy, 0, DhBytes);
            BigInteger shared = BigInteger.ModPow(deckPub, priv, DhP);
            byte[] sharedLe = BigToUnsignedLe256(shared);

            byte[] dhKey = ComputeSha256(Concat(Encoding.ASCII.GetBytes("SCX-DH-V1|"), sessIdCopy, sharedLe));
            byte[] pinBytes = Encoding.ASCII.GetBytes(pin4);
            byte[] devBytes = BitConverter.GetBytes(devId);

            byte[] pcProofMsg = Concat(Encoding.ASCII.GetBytes("PC-PIN-PROOF|"), pinBytes, devBytes);
            byte[] pcProof = ComputeHmacSha256(dhKey, pcProofMsg, 0, pcProofMsg.Length);

            byte[] pairKeyMsg = Concat(Encoding.ASCII.GetBytes("SCX-PAIR-KEY-V1|"), pinBytes, devBytes);
            byte[] candidatePairKey = ComputeHmacSha256(dhKey, pairKeyMsg, 0, pairKeyMsg.Length);

            lock (_lock)
            {
                PendingSession cur;
                if (_pending.TryGetValue(devId, out cur) && FixedTimeEquals(cur.SessionId, sessIdCopy))
                    cur.CandidatePairKey = candidatePairKey;
            }

            byte[] scda = new byte[344];
            Buffer.BlockCopy(BitConverter.GetBytes(MagicPairAccept), 0, scda, 0, 4);
            Buffer.BlockCopy(sessIdCopy, 0, scda, 4, 16);
            Buffer.BlockCopy(BitConverter.GetBytes(devId), 0, scda, 20, 4);
            byte[] hostBytes = Encoding.UTF8.GetBytes(Environment.MachineName ?? "PC");
            Buffer.BlockCopy(hostBytes, 0, scda, 24, Math.Min(31, hostBytes.Length));
            Buffer.BlockCopy(pcPubLe, 0, scda, 56, DhBytes);
            Buffer.BlockCopy(pcProof, 0, scda, 312, 32);

            sendUdp(targetEp, scda);
            return true;
        }

        public bool HandlePairConfirm(byte[] data, int len, IPEndPoint remoteEp, out PairedDeckInfo pairedOut)
        {
            pairedOut = null;
            if (len < 52) return false;
            byte[] sessId = new byte[16];
            Buffer.BlockCopy(data, 4, sessId, 0, 16);
            byte[] gotConfirm = new byte[32];
            Buffer.BlockCopy(data, 20, gotConfirm, 0, 32);

            lock (_lock)
            {
                PruneExpiredLocked();
                PendingSession match = null;
                foreach (KeyValuePair<uint, PendingSession> kv in _pending)
                {
                    if (FixedTimeEquals(kv.Value.SessionId, sessId))
                    {
                        match = kv.Value;
                        break;
                    }
                }
                if (match == null || match.CandidatePairKey == null) return false;

                byte[] confirmMsg = Concat(Encoding.ASCII.GetBytes("DECK-CONFIRM|"), sessId);
                byte[] expectedConfirm = ComputeHmacSha256(match.CandidatePairKey, confirmMsg, 0, confirmMsg.Length);
                if (!FixedTimeEquals(expectedConfirm, gotConfirm)) return false;

                PairedDeckInfo info = new PairedDeckInfo
                {
                    DeviceId = match.DeviceId,
                    PairKey = match.CandidatePairKey,
                    DeviceName = match.DeviceName,
                    LastIp = remoteEp.Address.ToString(),
                    PairedUtcUnix = UnixNow(),
                    LastAcceptedSeq32 = 0,
                    HasSeq = false
                };
                _paired[info.DeviceId] = info;
                _pending.Remove(info.DeviceId);
                _lastPairedName = info.DeviceName;
                _lastPairedAtUtc = DateTime.UtcNow;
                SaveLocked();
                pairedOut = info;
                return true;
            }
        }

        public void HandlePairReject(byte[] data, int len)
        {
            if (len < 24) return;
            byte[] sessId = new byte[16];
            Buffer.BlockCopy(data, 4, sessId, 0, 16);
            uint attemptsLeft = BitConverter.ToUInt32(data, 20);

            lock (_lock)
            {
                foreach (KeyValuePair<uint, PendingSession> kv in _pending)
                {
                    if (FixedTimeEquals(kv.Value.SessionId, sessId))
                    {
                        kv.Value.CandidatePairKey = null;
                        kv.Value.AttemptsRemaining = (int)attemptsLeft;
                        kv.Value.LastResult = 2;
                        kv.Value.StatusMessage = attemptsLeft == 0
                            ? "Too many wrong tries — check the new PIN on the Deck."
                            : ("Incorrect PIN (" + attemptsLeft.ToString(CultureInfo.InvariantCulture) + " tries left).");
                        break;
                    }
                }
            }
        }

        public bool VerifyAuthenticatedFrame(byte[] data, int len, IPEndPoint remoteEp, out uint deviceId, out bool notPaired)
        {
            deviceId = 0;
            notPaired = false;
            if (len != 68 && len != 132 && len != 104)
            {
                if (len >= 16) deviceId = BitConverter.ToUInt32(data, len - 12);
                notPaired = true;
                return false;
            }

            uint seq32 = BitConverter.ToUInt32(data, len - 16);
            deviceId = BitConverter.ToUInt32(data, len - 12);
            ulong gotTag = BitConverter.ToUInt64(data, len - 8);

            PairedDeckInfo info;
            lock (_lock)
            {
                if (!_paired.TryGetValue(deviceId, out info))
                {
                    notPaired = true;
                    return false;
                }
            }

            byte[] mac;
            lock (info.HmacLock)
            {
                if (info.CachedHmac == null)
                    info.CachedHmac = new HMACSHA256(info.PairKey);
                mac = info.CachedHmac.ComputeHash(data, 0, len - 8);
            }
            ulong expectedTag = BitConverter.ToUInt64(mac, 0);
            if (expectedTag != gotTag) return false;

            lock (_lock)
            {
                if (!_paired.TryGetValue(deviceId, out info)) { notPaired = true; return false; }
                // Replay protection (allow modest out-of-order window of 256 frames)
                if (info.HasSeq)
                {
                    int delta = unchecked((int)(seq32 - info.LastAcceptedSeq32));
                    if (delta <= -256) return false;
                    if (delta > 0) info.LastAcceptedSeq32 = seq32;
                }
                else
                {
                    info.LastAcceptedSeq32 = seq32;
                    info.HasSeq = true;
                }
                string ip = remoteEp.Address.ToString();
                if (!string.Equals(info.LastIp, ip, StringComparison.Ordinal))
                {
                    info.LastIp = ip;
                }
                return true;
            }
        }

        public bool VerifyAuthenticatedBye(byte[] data, int len, out uint deviceId)
        {
            deviceId = 0;
            if (len < 20)
            {
                if (len >= 8) deviceId = BitConverter.ToUInt32(data, 4);
                return false;
            }
            deviceId = BitConverter.ToUInt32(data, 4);
            ulong gotTag = BitConverter.ToUInt64(data, 12);
            byte[] keyCopy;
            lock (_lock)
            {
                PairedDeckInfo info;
                if (!_paired.TryGetValue(deviceId, out info)) return false;
                keyCopy = info.PairKey;
            }
            byte[] mac = ComputeHmacSha256(keyCopy, data, 0, 12);
            return BitConverter.ToUInt64(mac, 0) == gotTag;
        }
    }

    internal sealed class DeckPinDialog : Form
    {
        private readonly DeckPairingManager _mgr;
        private readonly Func<uint, string, Tuple<bool, string>> _onSubmitPin;
        private readonly Label _lblTitle;
        private readonly Label _lblReq;
        private readonly TextBox _txtPin;
        private readonly Button _btnPair;
        private readonly Label _lblStatus;
        private readonly ListBox _lstPaired;
        private readonly Button _btnUnpair;
        private readonly Timer _timer;
        private uint _activeDevId = 0;
        private bool _closePending = false;
        private DateTime _closeAt = DateTime.MaxValue;

        public DeckPinDialog(DeckPairingManager mgr, Func<uint, string, Tuple<bool, string>> onSubmitPin)
        {
            _mgr = mgr;
            _onSubmitPin = onSubmitPin;

            Text = "Steam Deck PIN Pairing";
            Size = new Size(410, 340);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(18, 22, 28);
            ForeColor = Color.FromArgb(230, 237, 243);
            TopMost = true;

            _lblTitle = new Label
            {
                Text = "Enter Steam Deck Pairing PIN",
                Font = new Font("Segoe UI", 12.0f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(20, 14),
                Size = new Size(360, 26)
            };
            _lblReq = new Label
            {
                Text = "Waiting for Steam Deck pairing request...",
                Font = new Font("Segoe UI", 9.0f),
                ForeColor = Color.FromArgb(157, 176, 196),
                Location = new Point(20, 42),
                Size = new Size(360, 22)
            };
            _txtPin = new TextBox
            {
                MaxLength = 4,
                TextAlign = HorizontalAlignment.Center,
                Font = new Font("Consolas", 20.0f, FontStyle.Bold),
                BackColor = Color.FromArgb(12, 17, 24),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(120, 74),
                Size = new Size(150, 40)
            };
            _txtPin.KeyPress += (s, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                    e.Handled = true;
            };
            _btnPair = new Button
            {
                Text = "Pair & Connect",
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(26, 159, 255),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Location = new Point(120, 122),
                Size = new Size(150, 32)
            };
            _btnPair.Click += OnPairClick;

            _lblStatus = new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 9.0f),
                ForeColor = Color.FromArgb(143, 163, 184),
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(20, 160),
                Size = new Size(360, 22)
            };

            Label lblPaired = new Label
            {
                Text = "Paired Steam Decks:",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(157, 176, 196),
                Location = new Point(20, 192),
                Size = new Size(200, 18)
            };
            _lstPaired = new ListBox
            {
                BackColor = Color.FromArgb(12, 17, 24),
                ForeColor = Color.FromArgb(220, 230, 240),
                BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(20, 212),
                Size = new Size(255, 76)
            };
            _btnUnpair = new Button
            {
                Text = "Unpair",
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(58, 69, 86),
                ForeColor = Color.White,
                Location = new Point(284, 212),
                Size = new Size(96, 30)
            };
            _btnUnpair.Click += OnUnpairClick;

            Button btnClose = new Button
            {
                Text = "Close",
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(40, 48, 60),
                ForeColor = Color.White,
                Location = new Point(284, 258),
                Size = new Size(96, 30)
            };
            btnClose.Click += (s, e) => Close();

            AcceptButton = _btnPair;
            CancelButton = btnClose;
            Controls.AddRange(new Control[] { _lblTitle, _lblReq, _txtPin, _btnPair, _lblStatus, lblPaired, _lstPaired, _btnUnpair, btnClose });

            _timer = new Timer { Interval = 250 };
            _timer.Tick += (s, e) => RefreshUi();
            _timer.Start();
            RefreshUi();
            RefreshPairedList();
        }

        private sealed class PairedListEntry
        {
            public PairedDeckInfo Info;
            public override string ToString()
            {
                return Info.DeviceName + " (" + Info.LastIp + ")";
            }
        }

        private void RefreshPairedList()
        {
            PairedDeckInfo[] list = _mgr.ListPaired();
            _lstPaired.Items.Clear();
            for (int i = 0; i < list.Length; i++)
                _lstPaired.Items.Add(new PairedListEntry { Info = list[i] });
            _btnUnpair.Enabled = list.Length > 0;
        }

        private void OnPairClick(object sender, EventArgs e)
        {
            string pin = _txtPin.Text.Trim();
            Tuple<bool, string> res = _onSubmitPin(_activeDevId, pin);
            if (!res.Item1)
            {
                _lblStatus.ForeColor = Color.FromArgb(255, 139, 123);
                _lblStatus.Text = res.Item2;
                return;
            }
            _lblStatus.ForeColor = Color.FromArgb(143, 188, 255);
            _lblStatus.Text = "Verifying PIN...";
        }

        private void OnUnpairClick(object sender, EventArgs e)
        {
            PairedListEntry entry = _lstPaired.SelectedItem as PairedListEntry;
            if (entry == null) return;
            _mgr.Unpair(entry.Info.DeviceId);
            RefreshPairedList();
            _lblStatus.ForeColor = Color.FromArgb(255, 190, 120);
            _lblStatus.Text = "Unpaired " + entry.Info.DeviceName + ".";
        }

        private void RefreshUi()
        {
            if (_closePending && DateTime.UtcNow >= _closeAt)
            {
                Close();
                return;
            }
            PendingPairSnapshot snap = _mgr.GetPendingSnapshot();
            if (snap.HasPending)
            {
                _activeDevId = snap.DeviceId;
                _lblReq.Text = string.Format("Request from: {0} ({1}) • {2}s left", snap.DeviceName, snap.RemoteIp, snap.SecondsLeft);
                _btnPair.Enabled = true;
                if (snap.LastResult == 2)
                {
                    _lblStatus.ForeColor = Color.FromArgb(255, 139, 123);
                    _lblStatus.Text = snap.StatusMessage;
                }
                else if (snap.LastResult == 1)
                {
                    _lblStatus.ForeColor = Color.FromArgb(143, 188, 255);
                    _lblStatus.Text = snap.StatusMessage;
                }
            }
            else if (snap.LastResult == 3)
            {
                _btnPair.Enabled = false;
                _lblReq.Text = "Connection secured!";
                _lblStatus.ForeColor = Color.FromArgb(76, 195, 138);
                _lblStatus.Text = snap.StatusMessage;
                if (!_closePending)
                {
                    RefreshPairedList();
                    _closePending = true;
                    _closeAt = DateTime.UtcNow.AddMilliseconds(900);
                }
            }
            else
            {
                _activeDevId = 0;
                _btnPair.Enabled = false;
                _lblReq.Text = "Waiting — tap Pair & Connect on your Steam Deck.";
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _timer != null) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
