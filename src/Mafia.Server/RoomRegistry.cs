using System.Collections.Concurrent;
using System.Security.Cryptography;
using Mafia.Core;

namespace Mafia.Server;

/// <summary>All rooms live in memory: a game takes minutes, so nothing is stored in a database.</summary>
public sealed class RoomRegistry(TimeProvider clock)
{
    private const int MaxRooms = 1000;
    private readonly ConcurrentDictionary<string, Room> _rooms = new();

    public IEnumerable<Room> All => _rooms.Values;

    public Room Create(GameSettings settings)
    {
        RoleDeck.Build(settings.Players, settings); // rejects settings that cannot be dealt
        if (_rooms.Count >= MaxRooms) throw new GameRuleException("The server is full, try again later.");

        while (true)
        {
            var room = new Room(RandomNumberGenerator.GetInt32(10_000).ToString("D4"), settings, clock, new Random());
            if (_rooms.TryAdd(room.Code, room)) return room;
        }
    }

    public Room Get(string code) =>
        _rooms.TryGetValue(code, out var room) ? room : throw new GameRuleException("There is no room with this code.");

    public void Remove(Room room) => _rooms.TryRemove(room.Code, out _);
}
