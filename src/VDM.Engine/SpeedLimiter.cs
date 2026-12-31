/* File Name: SpeedLimiter | Creator: VDM | Associated Files: Downloader, DownloadQueue | Exposed Vars: Limit | Exposed Funcs: Bite, Wait | Desc: One shared throttle for every stream of every download. Each read books time on the clock. */
namespace VDM.Engine;

public sealed class SpeedLimiter
{
    readonly Lock gate = new();
    DateTime next;

    public long Limit { get; set; } // 0 is no limit

    public int Bite(int max) => Limit <= 0 ? max : (int)Math.Clamp(Limit / 10, 1024, max); // small bites, smooth speed

    TimeSpan Book(int bytes, long limit)
    {
        lock (gate)
        {
            var now = DateTime.UtcNow;
            next = (next < now ? now : next).AddSeconds((double)bytes / limit);
            return next - now;
        }
    }

    public async ValueTask Wait(int bytes, CancellationToken stop)
    {
        if (Limit is > 0 and var limit && Book(bytes, limit) is { TotalMilliseconds: > 5 } nap) await Task.Delay(nap, stop);
    }
}
