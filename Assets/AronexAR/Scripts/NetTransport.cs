using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;

namespace Aronex
{
    public enum Msg : byte { Beacon = 1, Join, Welcome, Lobby, Pose, Shot, Hit, Kill, Respawn, Phase, Ready, Grenade, Leave, Deny, Probe, Team, Pickup, PickupGone, Take }

    /// <summary>Tiny UDP socket wrapper: a background thread receives, the main thread drains the inbox.</summary>
    public class NetTransport : IDisposable
    {
        public const int GamePort = 47820, DiscoveryPort = 47821;

        Socket sock;
        Thread rx;
        volatile bool running;
        public readonly ConcurrentQueue<KeyValuePair<IPEndPoint, byte[]>> Inbox = new ConcurrentQueue<KeyValuePair<IPEndPoint, byte[]>>();
        public int Port { get; private set; }

        public bool Open(int port)
        {
            try
            {
                sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                sock.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                sock.EnableBroadcast = true;
                sock.Bind(new IPEndPoint(IPAddress.Any, port));
                Port = ((IPEndPoint)sock.LocalEndPoint).Port;
                running = true;
                rx = new Thread(Loop) { IsBackground = true, Name = "AronexNet" };
                rx.Start();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Aronex] UDP open failed on port " + port + ": " + e.Message);
                Dispose();
                return false;
            }
        }

        void Loop()
        {
            var buf = new byte[4096];
            EndPoint ep = new IPEndPoint(IPAddress.Any, 0);
            while (running)
            {
                try
                {
                    int n = sock.ReceiveFrom(buf, ref ep);
                    if (n <= 0) continue;
                    var d = new byte[n];
                    Buffer.BlockCopy(buf, 0, d, 0, n);
                    Inbox.Enqueue(new KeyValuePair<IPEndPoint, byte[]>((IPEndPoint)ep, d));
                }
                catch (SocketException) { if (!running) break; }
                catch (ObjectDisposedException) { break; }
                catch (Exception) { if (!running) break; }
            }
        }

        public void Send(IPEndPoint ep, byte[] d)
        {
            if (sock == null || ep == null) return;
            try { sock.SendTo(d, ep); } catch (Exception) { }
        }

        public void Dispose()
        {
            running = false;
            try { sock?.Close(); } catch (Exception) { }
            sock = null;
        }

        // ---------- addresses ----------

        /// <summary>Broadcast addresses for every local IPv4 network (plus 255.255.255.255).</summary>
        public static List<IPAddress> BroadcastAddresses()
        {
            var list = new List<IPAddress> { IPAddress.Broadcast };
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ua.Address)) continue;
                        IPAddress mask = null;
                        try { mask = ua.IPv4Mask; } catch (Exception) { }
                        byte[] ip = ua.Address.GetAddressBytes();
                        byte[] m = mask != null && mask.GetAddressBytes().Length == 4 ? mask.GetAddressBytes() : new byte[] { 255, 255, 255, 0 };
                        var b = new byte[4];
                        for (int i = 0; i < 4; i++) b[i] = (byte)(ip[i] | ~m[i]);
                        var addr = new IPAddress(b);
                        if (!list.Contains(addr)) list.Add(addr);
                    }
                }
            }
            catch (Exception) { }
            return list;
        }

        /// <summary>This phone's address on the local Wi-Fi / hotspot, for "join by IP".</summary>
        public static string LocalIP()
        {
            try
            {
                using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    s.Connect("10.255.255.255", 1);
                    var ip = ((IPEndPoint)s.LocalEndPoint).Address;
                    if (!IPAddress.IsLoopback(ip) && !ip.Equals(IPAddress.Any)) return ip.ToString();
                }
            }
            catch (Exception) { }
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                            return ua.Address.ToString();
                }
            }
            catch (Exception) { }
            return "?";
        }

        /// <summary>The Wi-Fi gateway. When you are connected to a friend's hotspot, this is the host phone.</summary>
        public static IPAddress Gateway()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                {
                    var act = up.GetStatic<AndroidJavaObject>("currentActivity");
                    var wifi = act.Call<AndroidJavaObject>("getSystemService", "wifi");
                    var dhcp = wifi.Call<AndroidJavaObject>("getDhcpInfo");
                    int g = dhcp.Get<int>("gateway");
                    if (g != 0) return new IPAddress(new[] { (byte)g, (byte)(g >> 8), (byte)(g >> 16), (byte)(g >> 24) });
                }
            }
            catch (Exception) { }
#endif
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var g in ni.GetIPProperties().GatewayAddresses)
                        if (g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) return g.Address;
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>Short room code for this phone's address: the last two numbers of the IP in base 32.</summary>
        public static string RoomCode(string ip)
        {
            if (!IPAddress.TryParse(ip ?? "", out var a)) return "----";
            var b = a.GetAddressBytes();
            int v = b[2] * 256 + b[3];
            const string digits = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";   // no 0/O or 1/I
            var c = new char[4];
            for (int i = 3; i >= 0; i--) { c[i] = digits[v % 32]; v /= 32; }
            return new string(c);
        }

        /// <summary>Turns a room code (or a plain IP) back into an address on this phone's network.</summary>
        public static IPAddress FromRoomCode(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant().Replace(" ", "").Replace("-", "");
            if (IPAddress.TryParse(code, out var direct) && code.Contains(".")) return direct;
            if (code.Length != 4) return null;
            const string digits = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
            int v = 0;
            foreach (char ch in code)
            {
                int d = digits.IndexOf(ch == '0' ? 'O' : ch == '1' ? 'I' : ch);
                if (d < 0) return null;
                v = v * 32 + d;
            }
            if (v > 65535) return null;
            if (!IPAddress.TryParse(LocalIP(), out var me)) return null;
            var b = me.GetAddressBytes();
            return new IPAddress(new[] { b[0], b[1], (byte)(v / 256), (byte)(v % 256) });
        }

        /// <summary>Every other address on this phone's /24 network (for the unicast room sweep).</summary>
        public static List<IPAddress> Subnet()
        {
            var list = new List<IPAddress>();
            if (!IPAddress.TryParse(LocalIP(), out var me)) return list;
            var b = me.GetAddressBytes();
            for (int i = 1; i < 255; i++)
                if (i != b[3]) list.Add(new IPAddress(new[] { b[0], b[1], b[2], (byte)i }));
            return list;
        }

        // ---------- Android: allow receiving broadcast packets ----------
#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject mlock;
#endif
        public static void AcquireMulticast()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                if (mlock != null) return;
                using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                {
                    var act = up.GetStatic<AndroidJavaObject>("currentActivity");
                    var wifi = act.Call<AndroidJavaObject>("getSystemService", "wifi");
                    mlock = wifi.Call<AndroidJavaObject>("createMulticastLock", "aronex");
                    mlock.Call("setReferenceCounted", false);
                    mlock.Call("acquire");
                }
            }
            catch (Exception e) { Debug.LogWarning("[Aronex] Multicast lock: " + e.Message); mlock = null; }
#endif
        }

        public static void ReleaseMulticast()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try { mlock?.Call("release"); } catch (Exception) { }
            mlock = null;
#endif
        }
    }

    /// <summary>Packet writer / reader helpers.</summary>
    public class Pkt
    {
        readonly MemoryStream ms = new MemoryStream(256);
        public readonly BinaryWriter W;
        public Pkt(Msg type, byte sender, ushort seq)
        {
            W = new BinaryWriter(ms);
            W.Write((byte)type);
            W.Write(sender);
            W.Write(seq);
        }
        public Pkt V(Vector3 v) { W.Write(v.x); W.Write(v.y); W.Write(v.z); return this; }
        public byte[] Bytes => ms.ToArray();
        public static Vector3 ReadV(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    }
}
