using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using Nagi.Core;
using Nagi.GameAdapters;
using Decoder = Nagi.GameAdapters.Decoder;

namespace Nagi.Server;

/// <summary>Single-threaded arbitration. A missing poll is never turned into a second copy of a frame.</summary>
[SupportedOSPlatform("windows")]
internal sealed class LiveInput : IDisposable
{
    private readonly Options options;
    private readonly Live live;
    private readonly HubReceiver hub;
    private readonly SharedPages evo = SharedPages.Evo(), ac = SharedPages.Ac();
    private readonly Socket? socket;
    private readonly byte[] datagram = new byte[65536];
    private byte[]? priorDatagram;
    private HubMessage? previousHub;
    private long evoProbe, acProbe, lastPrimaryUs = -10_000_000;
    private string? primary;
    private Phase primaryPhase;
    public bool PinnedPause { get; private set; }

    public LiveInput(Options options, Live live, HubReceiver hub)
    {
        this.options = options;
        this.live = live;
        this.hub = hub;
        if (options.DirtGame != null)
        {
            try
            {
                socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)
                    { Blocking = false, ExclusiveAddressUse = true, ReceiveBufferSize = 65536 };
                socket.Bind(new IPEndPoint(IPAddress.Loopback, options.DirtPort));
                live.Udp = "Listening";
            }
            catch (SocketException)
            {
                socket?.Dispose();
                socket = null;
                live.Udp = "PortUnavailable";
            }
        }
    }

    public Reading? Next(long utc, long us)
    {
        PinnedPause = false;
        var aux = hub.Latest;
        if (aux != null && (utc - aux.ReceivedMs is < -100 or > 400 || utc - aux.SourceMs is < -100 or > 750)) aux = null;
        live.Hub = !options.SimHub ? "Disabled" : aux == null ? "Waiting" : "Connected";
        if (aux != null) live.BridgeDropped = aux.Dropped;
        var dirt = DrainUdp();
        var next = ProbeSource(evo, Wire.Evo, ref evoProbe, utc, us, aux);
        if (next != null || PinnedPause || (primary == Wire.Evo && us - lastPrimaryUs < 1_200_000)) return next;
        next = ProbeSource(ac, Wire.Ac, ref acProbe, utc, us, aux);
        if (next != null || PinnedPause || (primary == Wire.Ac && us - lastPrimaryUs < 1_200_000)) return next;
        if (dirt != null)
        {
            if (dirt.AsSpan().SequenceEqual(priorDatagram)) { live.Duplicates++; return null; }
            priorDatagram = dirt;
            var raw = new Snapshot(utc, us, Wire.Udp, dirt, [], Encoding.UTF8.GetBytes(options.DirtGame!));
            return new(raw, Dirt.Decode(raw));
        }
        if (aux == null || aux.Data.Phase == Phase.Waiting || ReferenceEquals(previousHub, aux)) return null;
        var prior = previousHub;
        previousHub = aux;
        if (prior != null && SameValues(prior.Payload, aux.Payload))
        {
            live.Duplicates++;
            PinnedPause = aux.Data.Phase == Phase.Paused;
            return null;
        }
        return new(new(utc, us, Wire.Bridge, aux.Payload, [], []), aux.Data);
    }

    private Reading? ProbeSource(SharedPages pages, string game, ref long due, long utc, long us, HubMessage? aux)
    {
        if (us < due) return null;
        var p = pages.PhysicsUpdates;
        var g = pages.GraphicsUpdates;
        Probe result = pages.Poll(utc, us, out var raw);
        if (result is Probe.Missing or Probe.Denied or Probe.Unsupported)
        {
            due = us + 450_000;
            if (result == Probe.Denied) live.Error = "MappingAccessDenied";
            if (result == Probe.Unsupported) live.Error = "UnsupportedPage";
            return null;
        }
        if (result == Probe.Torn) { live.Torn++; return null; }
        if (result == Probe.Duplicate)
        {
            live.Duplicates++;
            PinnedPause = primary == game && primaryPhase == Phase.Paused;
            return null;
        }
        var sample = Decoder.Decode(raw!);
        if (sample.Phase == Phase.Waiting) { due = us + 250_000; return null; }
        primary = game;
        primaryPhase = sample.Phase;
        lastPrimaryUs = us;
        live.PhysicsBytes = pages.PhysicsBytes;
        live.GraphicsBytes = pages.GraphicsBytes;
        live.StaticBytes = pages.StaticBytes;
        if (p != pages.PhysicsUpdates) { live.Physics++; live.PhysTick = Environment.TickCount64; }
        if (g != pages.GraphicsUpdates) { live.Graphics++; live.GraphTick = Environment.TickCount64; }
        if (sample.Phase == Phase.Live && (us - pages.LastGraphicsUs > 1_200_000 || us - pages.LastPhysicsUs > 1_200_000))
        {
            // Preserve the pages privately, but do not use a frozen timer or pedal reading for a lap.
            return new(raw! with { StalePages = true }, sample with { Phase = Phase.Stale });
        }
        if (aux != null && SimHub.Matches(sample, aux.Data))
        {
            raw = raw! with { Auxiliary = aux.Payload };
            sample = SimHub.Merge(sample, aux.Data);
        }
        return new(raw!, sample);
    }

    private byte[]? DrainUdp()
    {
        if (socket == null) return null;
        byte[]? latest = null;
        try
        {
            // Drain the OS backlog but emit at most one observed state per sampling instant.
            for (int i = 0; i < 32 && socket.Poll(0, SelectMode.SelectRead); i++)
            {
                int count = socket.Receive(datagram, SocketFlags.None);
                if (count != 264) { live.Rejections++; continue; }
                if (latest != null) live.Dropped++;
                latest = datagram[..count];
            }
        }
        catch (SocketException e) when (e.SocketErrorCode is SocketError.WouldBlock or SocketError.ConnectionReset)
        { live.Rejections++; }
        return latest;
    }

    private static bool SameValues(byte[] oldData, byte[] data)
    {
        using var a = JsonDocument.Parse(oldData);
        using var b = JsonDocument.Parse(data);
        static bool Contains(JsonElement left, JsonElement right)
        {
            foreach (var field in left.EnumerateObject())
                if (field.Name is not ("SourceUtc" or "Dropped" or "PacketTime") &&
                    (!right.TryGetProperty(field.Name, out var value) || !JsonElement.DeepEquals(field.Value, value)))
                    return false;
            return true;
        }
        return Contains(a.RootElement, b.RootElement) && Contains(b.RootElement, a.RootElement);
    }

    public void Dispose() => socket?.Dispose();
}
