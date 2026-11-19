using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

static class Program {
 static int count;
 static void Assert(bool value,string name) { count++; if(!value) throw new Exception(name); }
 static void Main() {
  var empty=new HashSet<Vector2Int>(); var start=new Vector2Int(6,4);
  var deltas=new[]{new Vector2Int(0,1),new Vector2Int(-1,0),new Vector2Int(1,0),new Vector2Int(0,-1)};
  for(int n=1;n<=3;n++) for(int code=0;code<(1<<(2*n));code++) {
   var commands=new CardDirection[n]; var expected=start; int c=code;
   for(int j=0;j<n;j++){commands[j]=(CardDirection)(c%4);expected+=deltas[c%4];c/=4;}
   var r=CommandSimulator.Evaluate(start,commands,13,9,empty);
   Assert(r.Valid && r.Destination==expected && r.Path.Count==n,"ordered program "+code+" length "+n);
  }
  foreach(CardDirection d in Enum.GetValues(typeof(CardDirection))) {
   var edge=d switch {CardDirection.North=>new Vector2Int(6,8),CardDirection.West=>new Vector2Int(0,4),CardDirection.East=>new Vector2Int(12,4),_=>new Vector2Int(6,0)};
   var r=CommandSimulator.Evaluate(edge,new[]{d},13,9,empty);Assert(!r.Valid&&r.InvalidCommand==0&&r.Destination==edge,"boundary "+d);
  }
  var blocked=new HashSet<Vector2Int>{start+Vector2Int.up};
  Assert(!CommandSimulator.Evaluate(start,new[]{CardDirection.North,CardDirection.South},13,9,blocked).Valid,"intermediate obstacle despite valid endpoint");
  Assert(CommandSimulator.Evaluate(start,new[]{CardDirection.North,CardDirection.South},13,9,empty).Destination==start,"return to start");
  try{CommandSimulator.Evaluate(start,Array.Empty<CardDirection>(),13,9,empty);throw new Exception("empty accepted");}catch(ArgumentException){count++;}
  CardDetection D(CardDirection d,float x,float confidence=1)=>new CardDetection(d,confidence,new Rect(x,.4f,.12f,.2f));
  var reader=new CardSequenceReader();
  var cards=new[]{D(CardDirection.East,.55f),D(CardDirection.North,.15f),D(CardDirection.West,.35f)};
  reader.Submit(cards,0);reader.Submit(cards,.2f);Assert(!reader.Ready(.2f),"requires three results");reader.Submit(cards,.4f);
  Assert(reader.Ready(.4f)&&reader.Sequence.SequenceEqual(new[]{CardDirection.North,CardDirection.West,CardDirection.East}),"left to right");
  Assert(!reader.Ready(1.3f),"stale results");
  reader.Submit(cards,.6f);reader.Submit(new[]{D(CardDirection.South,.2f)},.8f);Assert(!reader.Ready(.8f),"changed sequence resets stability");
  var duplicate=new[]{D(CardDirection.North,.2f),D(CardDirection.North,.201f,.9f)};
  reader.Submit(duplicate,1);reader.Submit(duplicate,1.2f);reader.Submit(duplicate,1.4f);Assert(reader.Ready(1.4f)&&reader.Sequence.Length==1,"NMS duplicate");
  var invalid=new[]{Array.Empty<CardDetection>(),new[]{D(CardDirection.North,.15f,.6f)},new[]{D(CardDirection.North,.15f),D(CardDirection.East,.2f)},new[]{D(CardDirection.North,.09f)},new[]{D(CardDirection.North,.11f),D(CardDirection.West,.29f),D(CardDirection.East,.47f),D(CardDirection.South,.65f)}};
  foreach(var sample in invalid){reader.Submit(sample,2);reader.Submit(sample,2.2f);reader.Submit(sample,2.4f);Assert(!reader.Ready(2.4f),"invalid row");}
  reader.Clear();Assert(!reader.Ready(0)&&reader.Sequence.Length==0,"clear");
  Console.WriteLine($"PASS: {count} assertions, including all 84 command sequences.");
 }
}
