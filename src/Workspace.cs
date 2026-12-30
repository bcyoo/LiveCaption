using CaptionEngine;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Speech.Recognition;
using System.Windows.Input;
using System.Windows.Threading;

namespace LiveCaption;

internal sealed record Line(string Stamp, string Text);
internal sealed class Workspace : Observable, IAsyncDisposable
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private StreamSession session = null!;
    private Task pending = Task.CompletedTask;
    private bool playing = true, rotate, silence, fileMode;
    public int Count { get; private set; }
    public string Usage { get; private set; } = "0";
    public string Session { get; private set; } = "";
    public string Elapsed { get; private set; } = "";
    public string Text { get; private set; } = "";
    public string English { get; private set; } = "확정 문장을 기다리고 있습니다.";
    public string Source => fileMode ? "로컬 WAV 음성 인식" : "모의 인식 스트림";
    public string Badge => fileMode ? "WINDOWS SPEECH" : "16 kHz   /   PCM 16";
    public string Mute => silence ? "신호 복원" : "무음 전송";
    public string Button => playing ? "일시 정지" : "데모 재생";
    public ObservableCollection<Line> Lines { get; } = [];
    public double[] Levels { get; private set; } = Enumerable.Repeat(3d, 76).ToArray();
    public ICommand Play { get; }
    public ICommand Switch { get; }
    public ICommand Silence { get; }
    public ICommand Choose { get; }
    public Workspace()
    {
        Play = ActionCommand(() =>
        {
            if (fileMode && !pending.IsCompleted) return;
            fileMode = false;
            playing = !playing;
        });
        Switch = ActionCommand(() => { if (!fileMode) { rotate = true; playing = true; } });
        Silence = ActionCommand(() => silence = !silence);
        Choose = ActionCommand(() =>
        {
            if (fileMode && !pending.IsCompleted) return;
            bool remembered = playing;
            playing = false;
            var d = new OpenFileDialog { Filter = "PCM audio (*.wav)|*.wav" };
            if (d.ShowDialog() != true) { playing = remembered; return; }
            fileMode = true;
            pending = OpenWave(pending, d.FileName);
        });
        timer.Tick += (_, _) => { if (playing && pending.IsCompleted) pending = Step(); };
    }

    private async Task OpenWave(Task prior, string file)
    {
        await prior;
        Status = "Windows에 설치된 인식기로 첫 발화를 처리합니다. 외부로 파일을 전송하지 않습니다.";
        Text = "음성 파일 분석 중…";
        Levels = Enumerable.Repeat(3d, 76).ToArray();
        Refresh();
        try
        {
            Text = await Task.Run(() =>
            {
                var available = SpeechRecognitionEngine.InstalledRecognizers();
                var engine = available.FirstOrDefault(r => r.Culture.Name == "ko-KR") ?? available.FirstOrDefault()
                    ?? throw new InvalidOperationException("설치된 Windows 음성 인식기가 없습니다.");
                using var local = new SpeechRecognitionEngine(engine);
                local.LoadGrammar(new DictationGrammar());
                local.SetInputToWaveFile(file);
                return local.Recognize(TimeSpan.FromSeconds(4))?.Text ?? "인식된 발화가 없습니다.";
            });
            Status = "파일의 첫 발화만 표시합니다. 오른쪽 이력과 집계, 번역은 모의 세션에서만 기록합니다.";
        }
        catch (Exception ex) { Text = "파일을 인식할 수 없습니다."; Status = ex.Message; }
        Refresh();
    }

    private async Task Step()
    {
        try
        {
            bool request = rotate;
            rotate = false;
            var update = await session.Next(request, silence);
            Session = $"S-{update.Stream:00}";
            Elapsed = TimeSpan.FromMilliseconds((update.Sample + 1) * 100L).ToString(@"mm\:ss\.f");
            Text = update.Final ? update.Text : update.Text + "…";
            Usage = update.Total.ToString("N0");
            Levels = [.. Levels[1..], 3 + update.Peak / 230d];
            if (update.Final)
            {
                English = update.English;
                Count++;
                Lines.Insert(0, new($"{Elapsed}   /   {Session}", Text));
                if (Lines.Count > 4) Lines.RemoveAt(4);
            }
            if (update.Handover)
                Status = $"{Session}의 첫 응답 확인   ·   합성 PCM과 정해진 자막으로 연결 교체를 검증합니다.";
            Refresh();
        }
        catch (Exception ex) { playing = false; Status = ex.Message; Refresh(); }
    }

    public async Task OpenAsync(bool preview)
    {
        session = await StreamSession.StartAsync();
        for (int i = 0; i < (preview ? 150 : 1); i++) await Step();
        if (!preview) timer.Start();
    }

    public async ValueTask DisposeAsync()
    {
        timer.Stop();
        await pending;
        if (session != null) await session.DisposeAsync();
    }
}
