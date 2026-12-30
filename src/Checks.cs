using CaptionEngine;
using System.Text;

namespace LiveCaption;

internal static class Checks
{
    public static async Task Run()
    {
        using (var ledger = new Ledger())
        {
            await Task.WhenAll(Enumerable.Range(1, 100).Reverse().Select(n => Task.Run(() => ledger.Apply("first", n))));
            Check.That(ledger.Apply("first", 90) == 100 && ledger.Apply("second", 33) == 133, "monotonic per-device usage");
        }
        await using var session = await StreamSession.StartAsync();
        var updates = new List<Update>();
        for (int i = 0; i < 180; i++) updates.Add(await session.Next(i == 29, i == 80));
        Check.That(updates.Select(x => x.Sample).SequenceEqual(Enumerable.Range(0, 180)), "all PCM frame IDs");
        Check.That(updates.Count(x => x.Handover) == 4 && updates[80].Peak == 0, "forced and scheduled stream rotation, silence");
        var finals = updates.Where(x => x.Final).ToArray();
        Check.That(finals.Length == 6 && finals.All(x => x.English.Length > 0), "six unique translations");
        Check.That(updates[^1].Total == finals.Sum(x => x.Text.EnumerateRunes().Count()), "ledger equals finalized text");
        var batch = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => session.Next(true)));
        Check.That(batch.Select(x => x.Sample).Distinct().Count() == 6, "serialized concurrent restart");
    }
}
