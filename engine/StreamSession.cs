using CaptionEngine.Transport;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Builder;
using System.Net;
using System.Buffers.Binary;
using System.Text;

namespace CaptionEngine;

public sealed record Update(int Sample, int Stream, string Text, bool Final, string English, long Total, int Peak, bool Handover);

public sealed class StreamSession : IAsyncDisposable
{
    private readonly Ledger ledger = new();
    private readonly SemaphoreSlim gate = new(1);
    private readonly CancellationTokenSource stop = new();
    private readonly WebApplication host;
    private readonly HttpClient http;
    private readonly GrpcChannel channel;
    private readonly ScriptedRecognizer.ScriptedRecognizerClient client;
    private AsyncDuplexStreamingCall<Sample, Caption>? call;
    private int cursor, streamNo, lastFinal = -1, chars;
    private int disposed;
    public static async Task<StreamSession> StartAsync()
    {
        var app = await FixtureServer.StartAsync();
        try { return new StreamSession(app); }
        catch { await app.DisposeAsync(); throw; }
    }
    private StreamSession(WebApplication host)
    {
        this.host = host;
        var uri = new Uri(host.Urls.Single());
        http = new HttpClient(new SocketsHttpHandler { UseProxy = false, EnableMultipleHttp2Connections = true })
        {
            BaseAddress = uri,
            DefaultRequestVersion = HttpVersion.Version20,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact
        };
        channel = GrpcChannel.ForAddress(uri, new GrpcChannelOptions { HttpClient = http });
        client = new(channel);
    }

    private static Sample Tone(int index, bool silence)
    {
        byte[] pcm = new byte[3200];
        if (!silence)
        {
            double amplitude = 10000 + 6200 * Math.Sin(index * .34) + 4000 * Math.Cos(index * .7);
            for (int i = 0; i < 1600; i++)
                BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i * 2),
                    (short)(Math.Sin(2 * Math.PI * 440 * i / 16000) * amplitude));
        }
        return new Sample { Index = index, Pcm = ByteString.CopyFrom(pcm) };
    }

    private static async Task<Caption> Read(AsyncDuplexStreamingCall<Sample, Caption> stream, Sample input, CancellationToken token)
    {
        await stream.RequestStream.WriteAsync(input).WaitAsync(token);
        if (!await stream.ResponseStream.MoveNext(token) || stream.ResponseStream.Current.Index != input.Index)
            throw new InvalidDataException("Caption sequence");
        return stream.ResponseStream.Current;
    }

    public async Task<Update> Next(bool rotate = false, bool silence = false)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        await gate.WaitAsync(stop.Token);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            var token = timeout.Token;
            var sample = Tone(cursor, silence);
            bool swap = call == null || rotate || cursor % 75 == 0;
            Caption response;
            if (swap)
            {
                // The existing stream stays alive while the first reply is verified.
                var candidate = client.Stream(cancellationToken: stop.Token);
                try { response = await Read(candidate, sample, token); }
                catch { candidate.Dispose(); throw; }
                call?.Dispose();
                call = candidate;
                streamNo++;
            }
            else
            {
                try { response = await Read(call!, sample, token); }
                catch { call?.Dispose(); call = null; throw; }
            }

            bool final = response.Final && response.Segment > lastFinal;
            string translation = "";
            if (final)
            {
                translation = await http.GetStringAsync($"/demo/translation/{response.Segment}", token);
                chars = checked(chars + response.Text.EnumerateRunes().Count());
                lastFinal = response.Segment;
            }
            long total = ledger.Apply("local", chars);
            cursor++;
            return new Update(sample.Index, streamNo, response.Text, final, translation, total, response.Peak, swap);
        }
        finally { gate.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        stop.Cancel();
        await gate.WaitAsync();
        try
        {
            call?.Dispose();
            channel.Dispose();
            http.Dispose();
            ledger.Dispose();
            await host.DisposeAsync();
        }
        finally { gate.Release(); stop.Dispose(); }
    }
}
