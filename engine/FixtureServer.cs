using System.Net;
using System.Buffers.Binary;
using CaptionEngine.Transport;
using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CaptionEngine;

public sealed class FixtureServer : ScriptedRecognizer.ScriptedRecognizerBase
{
    // Script data is deliberately independent of signal energy. This is not speech inference.
    internal static readonly (string Ko, string En)[] Script =
    [
        ("오디오 입력을 확인합니다.","Checking the audio input."),
        ("첫 문장을 자막으로 표시합니다.","Displaying the first caption."),
        ("다음 연결을 미리 준비합니다.","Preparing the next stream."),
        ("연결이 바뀌어도 자막은 이어집니다.","Captions continue across streams."),
        ("확정된 문장만 한 번씩 기록합니다.","Each final caption is recorded once."),
        ("마지막 문장을 화면에 표시합니다.","Displaying the last sentence.")
    ];

    public override async Task Stream(IAsyncStreamReader<Sample> input, IServerStreamWriter<Caption> output, ServerCallContext context)
    {
        await foreach (var sample in input.ReadAllAsync(context.CancellationToken))
        {
            if (sample.Index < 0 || sample.Pcm.Length != 3200)
                throw new RpcException(new Status(StatusCode.InvalidArgument, "100 ms 16 kHz mono PCM16 required"));
            int segment = sample.Index / 30;
            int step = sample.Index % 30;
            string text = Script[segment % Script.Length].Ko;
            int chars = Math.Min(text.Length, 1 + (int)(step / 27.0 * text.Length));
            int peak = 0;
            for (int i = 0; i < sample.Pcm.Length; i += 2)
                peak = Math.Max(peak, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(sample.Pcm.Span[i..])));
            await output.WriteAsync(new Caption
            {
                Index = sample.Index,
                Segment = segment,
                Text = text[..chars],
                Final = step == 29,
                Peak = peak
            });
        }
    }

    internal static async Task<WebApplication> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [] });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(o => o.Listen(IPAddress.Loopback, 0,
            listen => listen.Protocols = HttpProtocols.Http2));
        builder.Services.AddGrpc();
        var app = builder.Build();
        app.MapGrpcService<FixtureServer>();
        // Use the same local HTTP/2 listener to exercise cancellation and deadlines for REST.
        app.MapGet("/demo/translation/{segment:int}", (int segment) =>
            segment < 0 ? "" : Script[segment % Script.Length].En);
        try { await app.StartAsync(); return app; }
        catch { await app.DisposeAsync(); throw; }
    }
}
