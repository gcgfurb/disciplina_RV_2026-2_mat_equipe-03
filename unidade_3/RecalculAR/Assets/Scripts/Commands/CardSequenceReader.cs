using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public readonly struct CardDetection
{
    public readonly CardDirection Direction;
    public readonly float Confidence;
    // Upright displayed image coordinates, origin at bottom left.
    public readonly Rect Bounds;
    public CardDetection(CardDirection direction, float confidence, Rect bounds) {
        Direction = direction; Confidence = confidence; Bounds = bounds;
    }
}
public interface ICardRecognitionSource
{
    bool Available { get; }
    string Message { get; }
    event Action<IReadOnlyList<CardDetection>> Detections;
}
public sealed class CardSequenceReader
{
    public float ConfidenceThreshold = .75f, SuppressionIoU = .45f;
    public int RequiredResults = 3;
    public float StaleSeconds = .8f;
    public static readonly Rect ScanArea = new Rect(.1f, .35f, .8f, .3f);
    public CardDirection[] Sequence { get; private set; } = Array.Empty<CardDirection>();
    public bool Ready(float now) => consistent >= RequiredResults && now - last <= StaleSeconds;
    int consistent;
    float last = float.NegativeInfinity;
    public void Clear() { consistent = 0; last = float.NegativeInfinity; Sequence = Array.Empty<CardDirection>(); }
    public static float IoU(Rect a, Rect b) {
        float w = Mathf.Max(0, Mathf.Min(a.xMax,b.xMax)-Mathf.Max(a.xMin,b.xMin));
        float h = Mathf.Max(0, Mathf.Min(a.yMax,b.yMax)-Mathf.Max(a.yMin,b.yMin));
        return w*h / Mathf.Max(.000001f, a.width*a.height+b.width*b.height-w*h);
    }
    public void Submit(IReadOnlyList<CardDetection> input, float now) {
        var kept = new List<CardDetection>();
        foreach (var d in input.OrderByDescending(d => d.Confidence)) {
            if (d.Confidence < .25f || !ScanArea.Overlaps(d.Bounds)) continue;
            if (!kept.Any(k => IoU(k.Bounds,d.Bounds) > SuppressionIoU)) kept.Add(d);
        }
        kept.Sort((a,b) => a.Bounds.center.x.CompareTo(b.Bounds.center.x));
        bool valid = kept.Count >= 1 && kept.Count <= 3;
        foreach (var d in kept) valid &= d.Confidence >= ConfidenceThreshold &&
            d.Bounds.width > 0 && d.Bounds.height > 0 &&
            ScanArea.Contains(d.Bounds.min) && ScanArea.Contains(d.Bounds.max);
        for (int i=1;i<kept.Count;i++) {
            var a=kept[i-1].Bounds; var b=kept[i].Bounds;
            valid &= a.xMax < b.xMin && Mathf.Abs(a.center.y-b.center.y) < Mathf.Min(a.height,b.height)*.5f;
        }
        if (!valid) { Clear(); return; }
        var next=kept.Select(d=>d.Direction).ToArray();
        consistent = now-last <= StaleSeconds && next.SequenceEqual(Sequence) ? consistent+1 : 1;
        Sequence=next; last=now;
    }
}

#if UNITY_EDITOR
// Explicit test provider: never compiled into the Android player.
public sealed class EditorCardRecognitionSource : ICardRecognitionSource
{
    public bool Available => true;
    public string Message => "[TESTE EDITOR]";
    public event Action<IReadOnlyList<CardDetection>> Detections;
    public void Publish(IReadOnlyList<CardDirection> cards) {
        var detections=new List<CardDetection>();
        for(int i=0;i<cards.Count;i++) detections.Add(new CardDetection(cards[i],1,new Rect(.17f+i*.22f,.4f,.16f,.2f)));
        Detections?.Invoke(detections);
    }
}
#endif
