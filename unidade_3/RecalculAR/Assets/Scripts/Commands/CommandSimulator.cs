using System;
using System.Collections.Generic;
using UnityEngine;

public enum CardDirection { North, West, East, South }
public sealed class CommandResult
{
    public readonly List<Vector2Int> Path = new List<Vector2Int>();
    public Vector2Int Destination { get; internal set; }
    public int InvalidCommand { get; internal set; } = -1;
    public bool Valid => InvalidCommand < 0;
}
public static class CommandSimulator
{
    public static Vector2Int Delta(CardDirection d) => d switch {
        CardDirection.North => Vector2Int.up, CardDirection.West => Vector2Int.left,
        CardDirection.East => Vector2Int.right, CardDirection.South => Vector2Int.down,
        _ => throw new ArgumentOutOfRangeException(nameof(d)) };
    public static CommandResult Evaluate(Vector2Int start, IReadOnlyList<CardDirection> commands,
        int columns, int rows, ISet<Vector2Int> blocked)
    {
        if (commands == null || commands.Count < 1 || commands.Count > 3) throw new ArgumentException("Use 1\u20133 cards.");
        if (start.x < 0 || start.y < 0 || start.x >= columns || start.y >= rows || blocked.Contains(start))
            throw new ArgumentException("Invalid starting cell.");
        var r = new CommandResult { Destination = start };
        for (int i = 0; i < commands.Count; i++) {
            var next = r.Destination + Delta(commands[i]);
            if (next.x < 0 || next.y < 0 || next.x >= columns || next.y >= rows || blocked.Contains(next)) {
                r.InvalidCommand = i; return r;
            }
            r.Path.Add(next); r.Destination = next;
        }
        return r;
    }
}
