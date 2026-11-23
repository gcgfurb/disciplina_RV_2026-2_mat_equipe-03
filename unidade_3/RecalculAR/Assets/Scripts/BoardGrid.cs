using UnityEngine;

[DisallowMultipleComponent]
public sealed class BoardGrid : MonoBehaviour
{
    [SerializeField, Min(1)] private int columns = 13;
    [SerializeField, Min(1)] private int rows = 9;
    [Tooltip("Playable rectangle inside the printed border, in target-local metres.")]
    [SerializeField] private Vector2 size = new Vector2(1.0717f, 0.7411f);
    [SerializeField] private Vector2 center = new Vector2(-0.00058f, 0f);
    public int Columns => columns;
    public int Rows => rows;
    public Vector2 CellSize => new Vector2(size.x / columns, size.y / rows);
    public Vector2Int GoalTile => new Vector2Int(columns / 2, rows / 2);

    public bool TryGetTile(Vector3 worldPosition, out Vector2Int tile)
    {
        Vector3 local = transform.InverseTransformPoint(worldPosition);
        Vector2 offset = new Vector2(local.x, local.z) - center + size * 0.5f;
        tile = new Vector2Int(Mathf.FloorToInt(offset.x / CellSize.x), Mathf.FloorToInt(offset.y / CellSize.y));
        return Contains(tile);
    }

    public bool Contains(Vector2Int tile) => tile.x >= 0 && tile.x < columns && tile.y >= 0 && tile.y < rows;
    public bool IsCorner(Vector2Int tile) => Contains(tile) &&
        (tile.x == 0 || tile.x == columns - 1) && (tile.y == 0 || tile.y == rows - 1);

    public Vector3 LocalCenter(Vector2Int tile)
    {
        return new Vector3(center.x - size.x * 0.5f + (tile.x + 0.5f) * CellSize.x,
            0f, center.y - size.y * 0.5f + (tile.y + 0.5f) * CellSize.y);
    }

    public bool NearCenter(Vector3 worldPosition, Vector2Int tile, float fraction)
    {
        Vector3 delta = transform.InverseTransformPoint(worldPosition) - LocalCenter(tile);
        return Mathf.Abs(delta.x) <= CellSize.x * fraction && Mathf.Abs(delta.z) <= CellSize.y * fraction;
    }

    public bool IsBlocked(Vector2Int tile)
    {
        Transform obstacles = transform.Find("ObstaculosFixos");
        if (!obstacles) return false;
        foreach (Transform obstacle in obstacles)
        {
            if (!obstacle.gameObject.activeSelf || !obstacle.name.StartsWith("Obstaculo_") ||
                obstacle.name == "Obstaculo_Pendente") continue;
            var collider = obstacle.GetComponent<BoxCollider>();
            Vector3 position = collider ? collider.transform.TransformPoint(collider.center) : obstacle.position;
            if (TryGetTile(position, out var occupied) && occupied == tile) return true;
        }
        return false;
    }

    public bool CanPlaceObstacle(Vector2Int tile)
    {
        if (!Contains(tile) || IsCorner(tile) || tile == GoalTile || IsBlocked(tile)) return false;
        var movement = GetComponent<BoardMovementRules>();
        if (movement && movement.IsPlayerTile(tile)) return false;
        return KeepsGoalReachable(tile, movement);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Vector2 cell = CellSize;
        for (int x = 0; x <= columns; x++)
        {
            Vector3 p = LocalCenter(new Vector2Int(0, 0)) - new Vector3(cell.x, 0, cell.y) * 0.5f;
            p.x += x * cell.x;
            Gizmos.DrawLine(transform.TransformPoint(p), transform.TransformPoint(p + Vector3.forward * size.y));
        }
        for (int z = 0; z <= rows; z++)
        {
            Vector3 p = LocalCenter(new Vector2Int(0, 0)) - new Vector3(cell.x, 0, cell.y) * 0.5f;
            p.z += z * cell.y;
            Gizmos.DrawLine(transform.TransformPoint(p), transform.TransformPoint(p + Vector3.right * size.x));
        }
    }


    public void SnapObstacle(Transform copy, Vector2Int tile, Quaternion worldRotation, float height)
    {
        copy.rotation = worldRotation;
        copy.position = transform.TransformPoint(LocalCenter(tile));
        var bounds = new Bounds();
        bool first = true;
        foreach (var renderer in copy.GetComponentsInChildren<Renderer>(true))
        {
            var world = renderer.localBounds;
            for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                    {
                        var p = transform.InverseTransformPoint(renderer.transform.TransformPoint(world.center +
                            Vector3.Scale(world.extents, new Vector3(x, y, z))));
                        if (first) { bounds = new Bounds(p, Vector3.zero); first = false; }
                        else bounds.Encapsulate(p);
                    }
        }
        if (first) return;
        float factor = Mathf.Min(1f, CellSize.x * 0.88f / Mathf.Max(0.001f, bounds.size.x),
            CellSize.y * 0.88f / Mathf.Max(0.001f, bounds.size.z));
        Vector3 anchor = LocalCenter(tile);
        Vector3 origin = transform.InverseTransformPoint(copy.position);
        Vector3 scaledCenter = origin + (bounds.center - origin) * factor;
        float bottom = origin.y + (bounds.min.y - origin.y) * factor;
        copy.localScale *= factor;
        copy.position += transform.TransformVector(new Vector3(
            anchor.x - scaledCenter.x, height - bottom, anchor.z - scaledCenter.z));
    }


    private bool KeepsGoalReachable(Vector2Int candidate, BoardMovementRules movement)
    {
        // Include the proposed obstacle and search using only legal, orthogonal steps.
        var blocked = new bool[columns, rows];
        var reachable = new bool[columns, rows];
        for (int x = 0; x < columns; x++)
            for (int y = 0; y < rows; y++)
                blocked[x, y] = IsBlocked(new Vector2Int(x, y));
        blocked[candidate.x, candidate.y] = true;
        Vector2Int goal = GoalTile;
        if (blocked[goal.x, goal.y]) return false;

        var frontier = new System.Collections.Generic.Queue<Vector2Int>();
        reachable[goal.x, goal.y] = true;
        frontier.Enqueue(goal);
        while (frontier.Count > 0)
        {
            Vector2Int current = frontier.Dequeue();
            VisitReachableTile(current + Vector2Int.left, blocked, reachable, frontier);
            VisitReachableTile(current + Vector2Int.right, blocked, reachable, frontier);
            VisitReachableTile(current + Vector2Int.up, blocked, reachable, frontier);
            VisitReachableTile(current + Vector2Int.down, blocked, reachable, frontier);
        }

        // Protect all starting corners, plus current and last accepted player tiles.
        // Accepted tiles remain protected through tracking loss or an invalid move.
        for (int x = 0; x < columns; x++)
            for (int y = 0; y < rows; y++)
            {
                var tile = new Vector2Int(x, y);
                if (!reachable[x, y] &&
                    (IsCorner(tile) || (movement && movement.IsPlayerTile(tile))))
                    return false;
            }
        return true;
    }

    private void VisitReachableTile(Vector2Int tile, bool[,] blocked, bool[,] reachable,
        System.Collections.Generic.Queue<Vector2Int> frontier)
    {
        if (!Contains(tile) || blocked[tile.x, tile.y] || reachable[tile.x, tile.y]) return;
        reachable[tile.x, tile.y] = true;
        frontier.Enqueue(tile);
    }
}