using UnityEngine;

/// <summary>Pure movement validation, independent of Vuforia and frame rate.</summary>
public sealed class TileMovementState
{
    public bool HasStarted { get; private set; }
    public bool MustReturn { get; private set; }
    public Vector2Int LastTile { get; private set; }
    public bool CanCollect { get; private set; }
    private Vector2Int candidate;
    private bool settling;
    private float candidateSince;

    public void TrackingLost()
    {
        settling = false;
        CanCollect = false;
        // Never clear a violation or accept an unseen move during tracking loss.
    }

    public void Sample(Vector2Int tile, bool inside, bool nearCenter, bool grounded,
        bool blocked, bool corner, float now, float settleSeconds)
    {
        CanCollect = false;
        if (!HasStarted)
        {
            if (inside && corner && nearCenter && grounded && !blocked && Settled(tile, now, settleSeconds))
            {
                HasStarted = true;
                LastTile = tile;
            }
            else if (!inside || !corner || !nearCenter || !grounded || blocked) settling = false;
            return;
        }
        if (MustReturn)
        {
            if (inside && tile == LastTile && nearCenter && grounded)
            {
                if (Settled(tile, now, settleSeconds)) { MustReturn = false; settling = false; }
            }
            else settling = false;
            return;
        }
        int distance = Mathf.Abs(tile.x - LastTile.x) + Mathf.Abs(tile.y - LastTile.y);
        if (!inside || distance > 1 || (distance > 0 && blocked))
        {
            MustReturn = true;
            settling = false;
            return;
        }
        // Briefly lifting a physical piece for one adjacent step is allowed.
        // Only a stable placement on the board can advance the accepted position.
        if (!nearCenter || !grounded) { settling = false; return; }
        if (tile == LastTile)
        {
            settling = false;
            CanCollect = true;
            return;
        }
        if (Settled(tile, now, settleSeconds))
        {
            LastTile = tile;
            CanCollect = true;
            settling = false;
        }
    }

    private bool Settled(Vector2Int tile, float now, float seconds)
    {
        if (!settling || candidate != tile)
        {
            candidate = tile;
            candidateSince = now;
            settling = true;
        }
        return now - candidateSince >= seconds;
    }
}