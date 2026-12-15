using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace KPSOverlaySettings
{
    // The reader only publishes complete snapshots. All renderer state belongs to the Tick thread.
    sealed class OverlayFeed : IDisposable
    {
        const int MaxMessage = 1024 * 1024;
        readonly object gate = new object();
        readonly string path;
        readonly Stopwatch watch = Stopwatch.StartNew();
        TcpClient socket;
        bool disposed, resetPending;
        JMap pending, config = new JMap();
        double receivedAt, clockOffset, lastSeq, epoch, version = -1;
        bool synced;
        readonly bool demo;
        double lifetime;
        public ModeLook Mode { get; private set; }
        public StatsLook Stats { get; private set; }
        public string ModeName { get; private set; }
        public PreviewState State { get; private set; }
        public double Clock { get { return demo ? watch.Elapsed.TotalSeconds : synced ? watch.Elapsed.TotalSeconds + clockOffset : 0; } }

        const int Window = 600;
        int nextSample;
        readonly int[] samples = new int[Window];
        int sampleSecond, secondPeak;
        bool fading;
        double[] lastRelease;
        public int SampleWindow(int index, int windowSec) {
            int length = Math.Min(Window, Math.Max(15, windowSec));
            if (index < 0 || index >= length) throw new ArgumentOutOfRangeException("index");
            if(index==length-1) return secondPeak;
            return samples[(nextSample + Window - length + index + 1) % Window];
        }
        public int WindowPeak(int windowSec) {
            int length = Math.Min(Window, Math.Max(15, windowSec)), peak = 0;
            for (int i = 0; i < length; i++) peak = Math.Max(peak, SampleWindow(i, length));
            return peak;
        }
        void ResetRelease(int n) {
            lastRelease = new double[n];
            for (int i=0;i<n;i++) lastRelease[i] = double.NegativeInfinity;
        }
        public double Brightness(int i) {
            return State.Held[i] != null ? 1 : Math.Max(0, Math.Min(1, 1-(Clock-lastRelease[i])/.10));
        }
        bool AdvanceHistory(int second) {
            if (second <= sampleSecond) return false;
            int delta = second-sampleSecond, n = Math.Min(Window,delta);
            for (int i = 0; i < n; i++) {
                samples[nextSample] = i == 0 && delta <= Window ? secondPeak : 0;
                nextSample = (nextSample + 1) % Window;
            }
            sampleSecond = second; secondPeak = 0;
            return true;
        }

        bool lockedMode;

        public OverlayFeed(string path, bool demo = false, string initialMode = null)
        {
            this.demo = demo;
            this.path = path;
            LoadConfig();
            SetLook(!String.IsNullOrEmpty(initialMode) && ConfigStore.Modes(config).Has(initialMode)
                ? initialMode : config.Str("defaultMode", ""));
            State = new PreviewState(Mode.Keys.Length, 0) { GraphSample = SampleWindow };
            ResetRelease(State.Held.Length);
            if(demo) {
                for(int i=0;i<Window;i++) samples[i]=4+(int)Math.Round(2*Math.Sin(i*.11)+Math.Sin(i*.43));
                return;
            }
            new Thread(ReadLoop) { IsBackground = true, Name = "Overlay WebSocket" }.Start();
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                if (socket != null) socket.Close();
                Monitor.PulseAll(gate);
            }
        }

        void ReadLoop()
        {
            var parser = new JavaScriptSerializer { MaxJsonLength = MaxMessage };
            using (var random = RandomNumberGenerator.Create())
            while (true)
            {
                try
                {
                    using (var client = new TcpClient())
                    {
                        lock (gate) { if (disposed) return; socket = client; }
                        client.Connect(IPAddress.Loopback, 24170);
                        using (NetworkStream stream = client.GetStream())
                        {
                            stream.ReadTimeout = 5000;
                            stream.WriteTimeout = 5000;
                            Upgrade(stream, random);
                            stream.ReadTimeout = 90000; // The idle backend pings every 30 seconds.
                            var ready=Encoding.ASCII.GetBytes("ready");
                            bool first = true;
                            using (var message = new MemoryStream())
                            {
                                while (ReadMessage(stream, random, message))
                                {
                                    SendFrame(stream,random,0x81,ready);
                                    double arrival = watch.Elapsed.TotalSeconds;
                                    JMap snap;
                                    try
                                    {
                                        var raw = parser.DeserializeObject(Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length)) as Dictionary<string, object>;
                                        if (raw == null || !raw.ContainsKey("now")) continue;
                                        snap = JMap.FromDict(raw);
                                    }
                                    catch (ArgumentException) { continue; }
                                    catch (InvalidOperationException) { continue; }
                                    lock (gate)
                                    {
                                        if (disposed) return;
                                        resetPending |= first || (pending != null && (pending.Num("epoch", 0) != snap.Num("epoch", 0)
                                            || pending.Num("seq", 0) > snap.Num("seq", 0) || pending.Str("mode", "") != snap.Str("mode", "")));
                                        pending = snap;
                                        receivedAt = arrival;
                                    }
                                    first = false;
                                }
                            }
                        }
                    }
                }
                catch (IOException) { }
                catch (SocketException) { }
                // Closing a TcpClient during Connect/GetStream can report either
                // ObjectDisposedException or InvalidOperationException on Framework.
                catch (InvalidOperationException) { }
                lock (gate)
                {
                    socket = null;
                    pending = null;
                    resetPending = true;
                    if (disposed) return;
                    Monitor.Wait(gate, 1000);
                }
            }
        }

        static void Upgrade(Stream stream, RandomNumberGenerator random)
        {
            byte[] nonce = new byte[16];
            random.GetBytes(nonce);
            string key = Convert.ToBase64String(nonce);
            byte[] request = Encoding.ASCII.GetBytes("GET /ws/live HTTP/1.1\r\nHost: 127.0.0.1:24170\r\nOrigin: http://127.0.0.1:24170\r\n"
                + "Upgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: " + key + "\r\n\r\n");
            stream.Write(request, 0, request.Length);
            var header = new StringBuilder();
            int suffix = 0;
            while (suffix != 0x0d0a0d0a)
            {
                if (header.Length >= 16384) throw new IOException("Oversized upgrade response");
                int b = ReadByte(stream);
                header.Append((char)b);
                suffix = unchecked((suffix << 8) | b);
            }
            string[] lines = header.ToString().Split(new string[] { "\r\n" }, StringSplitOptions.None);
            string[] status = lines[0].Split(' ');
            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in lines)
            {
                int split = line.IndexOf(':');
                if (split > 0) fields[line.Substring(0, split)] = line.Substring(split + 1).Trim();
            }
            string accept, upgrade, connection;
            using (SHA1 sha = SHA1.Create())
            {
                string expected = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                if (status.Length < 2 || status[0] != "HTTP/1.1" || status[1] != "101" || !fields.TryGetValue("Sec-WebSocket-Accept", out accept) || accept != expected
                    || !fields.TryGetValue("Upgrade", out upgrade) || !upgrade.Equals("websocket", StringComparison.OrdinalIgnoreCase)
                    || !fields.TryGetValue("Connection", out connection) || !Array.Exists(connection.Split(','), delegate(string t) { return t.Trim().Equals("Upgrade", StringComparison.OrdinalIgnoreCase); }))
                    throw new IOException("WebSocket upgrade declined");
            }
        }

        static int ReadByte(Stream stream)
        {
            int b = stream.ReadByte();
            if (b < 0) throw new EndOfStreamException();
            return b;
        }

        static void SendFrame(Stream stream,RandomNumberGenerator random,byte op,byte[] payload)
        {
            byte[] mask=new byte[4];
            random.GetBytes(mask);
            byte[] reply=new byte[6+payload.Length];
            reply[0]=op; reply[1]=(byte)(128 | payload.Length);
            Array.Copy(mask,0,reply,2,4);
            for(int i=0;i<payload.Length;i++) reply[6+i]=(byte)(payload[i]^mask[i%4]);
            stream.Write(reply,0,reply.Length);
        }

        static bool ReadMessage(Stream stream, RandomNumberGenerator random, MemoryStream message)
        {
            bool fragmented = false;
            message.SetLength(0);
            while (true)
            {
                int a = ReadByte(stream), b = ReadByte(stream), opcode = a & 15;
                bool final = (a & 128) != 0;
                int length = b & 127;
                if ((a & 112) != 0 || (b & 128) != 0 || (opcode >= 8 && (!final || length > 125))) throw new IOException("Invalid WebSocket frame");
                if (length >= 126)
                {
                    int bytes = length == 126 ? 2 : 8;
                    length = 0;
                    for (int i = 0; i < bytes; i++)
                    {
                        length = length * 256 + ReadByte(stream);
                        if (length > MaxMessage) throw new IOException("Oversized WebSocket frame");
                    }
                }
                if (opcode < 8 && length + message.Length > MaxMessage) throw new IOException("Oversized WebSocket message");
                byte[] payload = new byte[length];
                for (int offset = 0; offset < length; )
                {
                    int n = stream.Read(payload, offset, length - offset);
                    if (n == 0) throw new EndOfStreamException();
                    offset += n;
                }
                if (opcode == 8 || opcode == 9)
                {
                    SendFrame(stream,random,(byte)(opcode == 8 ? 0x88 : 0x8a),payload);
                    if (opcode == 8) return false;
                    continue;
                }
                if (opcode == 10) continue;
                if ((fragmented && opcode != 0) || (!fragmented && opcode != 1 && opcode != 2)) throw new IOException("Invalid message opcode");
                message.Write(payload, 0, length);
                fragmented = !final;
                if (final) return true;
            }
        }

        public bool Tick()
        {
            if(demo) {
                double now=Clock;
                State.LiveTotal=null;
                State.Advance(now,true,lifetime);
                State.LiveKps=State.Kps; State.LiveAverage=State.Average(now);
                State.LiveTotal=State.Total.ToString(); State.LiveSession=State.Total;
                AdvanceHistory((int)now); secondPeak=Math.Max(secondPeak,State.LiveKps);
                return true;
            }
            JMap snap;
            bool reset;
            double arrival;
            lock (gate)
            {
                snap = pending; pending = null;
                reset = resetPending; resetPending = false;
                arrival = receivedAt;
            }
            if (reset && snap == null && synced) {
                ResetPreviewState();
                return true;
            }
            bool moved = false;
            if (snap != null) {
                moved = AdvanceHistory((int)arrival);
                Apply(snap, arrival, reset);
                secondPeak = Math.Max(secondPeak,State.LiveKps);
            }
            moved |= AdvanceHistory((int)watch.Elapsed.TotalSeconds);
            if (watch.Elapsed.TotalSeconds-arrival >= 1) State.LiveKps = 0;
            bool wasFading = fading; fading = false;
            for (int i=0;i<lastRelease.Length;i++) fading |= State.Held[i] == null && Brightness(i)>0;
            bool animated = State.Bars.Count != 0;
            State.Advance(Clock, false, lifetime);
            return snap != null || animated || moved || fading || wasFading;
        }

        void Apply(JMap snap, double arrival, bool reset)
        {
            double nextVersion = snap.Num("configVersion", 0);
            bool reload = !lockedMode && (version != nextVersion || !synced);
            if (reload)
            {
                if (LoadConfig()) version = nextVersion;
            }
            string name = snap.Str("mode", "");
            string game = snap.Str("gameMode", "");
            if (name.Length == 0 && game.Length == 0) name = config.Str("defaultMode", "");
            if (lockedMode && ModeName != name)
            {
                if (synced) ResetPreviewState();
                return;
            }
            double seq = snap.Num("seq", 0), nextEpoch = snap.Num("epoch", 0);
            reset |= !synced || epoch != nextEpoch || seq < lastSeq || ModeName != name;
            if (!lockedMode && (reload || ModeName != name || currentGame != game)) {
                currentGame = game;
                SetLook(name);
            }
            int lanes = Mode.Keys.Length;
            if (reset || lanes != State.Held.Length)
            {
                var fresh = new PreviewState(lanes, 0) { GraphSample = SampleWindow };
                if (!reset)
                {
                    foreach (var bar in State.Bars) if (bar.Lane < lanes) fresh.Bars.Add(bar);
                    Array.Copy(State.Held, fresh.Held, Math.Min(lanes, State.Held.Length));
                }
                State = fresh; ResetRelease(lanes);
            }
            if (reset) lastSeq = 0;
            epoch = nextEpoch;
            double serverTime = snap.Num("now", 0) / 1000;
            clockOffset = serverTime - arrival;
            synced = true;
            object[] events = snap.Get("events") as object[];
            if (events != null) foreach (object item in events)
            {
                object[] e = item as object[];
                if (e == null || e.Length < 4 || !(e[0] is double) || !(e[1] is double)) continue;
                double eventSeq = (double)e[0];
                int lane = (int)(double)e[1];
                if (eventSeq <= lastSeq || lane < 0 || lane >= lanes) continue;
                bool pressed = e[2] is bool ? (bool)e[2] : Number(e[2]) != 0;
                double time = e[3] is double ? (double)e[3] / 1000 : serverTime;
                SetHeld(lane, pressed, time);
                lastSeq = eventSeq;
            }
            lastSeq = seq;
            object[] counts = snap.Get("counts") as object[], down = snap.Get("down") as object[];
            for (int i = 0; i < lanes; i++)
            {
                State.Counts[i] = counts != null && i < counts.Length ? (long)Number(counts[i]) : 0;
                double start = down != null && i < down.Length ? Number(down[i]) / 1000 : 0;
                SetHeld(i, start > 0, start > 0 ? start : serverTime);
                if (start > 0) State.Held[i].Start = start;
            }
            if (State.Bars.Count > 600) State.Bars.RemoveRange(0, State.Bars.Count - 600);
            State.LiveTotal = Convert.ToString(snap.Get("total"), CultureInfo.InvariantCulture);
            if (String.IsNullOrEmpty(State.LiveTotal)) State.LiveTotal = "0";
            State.LiveSession = (long)snap.Num("session", 0);
            State.Peak = (int)snap.Num("peak", 0);
            State.LiveKps = (int)snap.Num("kps", 0);
            State.ElapsedMs = (long)snap.Num("elapsedMs",0);
            State.AvgHoldMs = (long)snap.Num("avgHoldMs",0);
            State.LastHoldMs = (long)snap.Num("lastHoldMs",0);
            State.LiveAverage = snap.Num("avg", 0);
        }

        bool LoadConfig()
        {
            try { config = ConfigStore.Load(path).Root; return true; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (FormatException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            return false;
        }

        string currentGame = "";
        public string GameLabel { get { return currentGame=="" ? ModeName : currentGame; } }
        void SetLook(string name)
        {
            JMap settings = ConfigStore.Modes(config).Get(name) as JMap;
            settings = GameRoutes.WithKeys(config,name,currentGame,settings);
            ApplyLook(name, ModeLook.From(settings), StatsLook.From(ConfigStore.Stats(config)));
        }

        void ResetPreviewState()
        {
            State = new PreviewState(Mode.Keys.Length, 0) { GraphSample = SampleWindow };
            ResetRelease(State.Held.Length);
            synced = false;
            if (!demo) { Array.Clear(samples, 0, Window); secondPeak = 0; }
        }

        // The editor supplies fresh looks, separate from the OBS preview's copies.
        public void SetPreviewLook(string name, ModeLook mode, StatsLook stats)
        {
            lockedMode = true;
            bool changed = ModeName != (name ?? "");
            ApplyLook(name, mode, stats);
            if (changed || State == null || State.Held.Length != Mode.Keys.Length) ResetPreviewState();
        }

        void ApplyLook(string name, ModeLook mode, StatsLook stats)
        {
            ModeName = name ?? "";
            Mode = mode;
            // Desktop coordinates are local to the content, never the OBS scene.
            Mode.CanvasWidth = Mode.CanvasHeight = Mode.X = Mode.Y = 0;
            Mode.Align = "center";
            Stats = stats;
            Stats.X = Stats.Y = 0;
            Stats.Align = "center";
            Stats.Gap = 8;
            lifetime = (Math.Max(360,PreviewRenderer.Measure(Mode, Stats).BarH) + Math.Max(0, Mode.Fade) * Math.Max(.25, Mode.Scale))
                / (Math.Max(40, Mode.Speed) * Math.Max(.25, Mode.Scale)) + .06;
        }

        static double Number(object value) { return value is double ? (double)value : 0; }

        void SetHeld(int lane, bool pressed, double time)
        {
            PreviewState.Stroke held = State.Held[lane];
            if (pressed && held == null)
            {
                var bar = new PreviewState.Stroke { Lane = lane, Start = time };
                State.Bars.Add(bar);
                State.Held[lane] = bar;
            }
            else if (!pressed && held != null)
            {
                lastRelease[lane] = time;
                held.End = Math.Max(time, held.Start);
                State.Held[lane] = null;
            }
        }
    }
}
