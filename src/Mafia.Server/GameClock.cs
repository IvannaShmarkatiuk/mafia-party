namespace Mafia.Server;

/// <summary>One background loop drives the timers and bots of all rooms.</summary>
public sealed class GameClock(RoomRegistry rooms, RoomNotifier notifier, ILogger<GameClock> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            foreach (var room in rooms.All)
            {
                try
                {
                    if (room.Tick()) await notifier.Push(room);
                    else if (room.IsAbandoned) rooms.Remove(room);
                }
                catch (Exception e)
                {
                    logger.LogError(e, "Room {Code} failed", room.Code);
                }
            }
        }
    }
}
