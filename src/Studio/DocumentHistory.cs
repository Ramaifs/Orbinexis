using System.Text.Json.Nodes;
namespace Studio;

public sealed class DocumentHistory {
 readonly List<string> states=new();
 int position=-1;
 public void Reset(JsonObject document){states.Clear();position=-1;Record(document);}
 public void Record(JsonObject document){var json=document.ToJsonString();if(position>=0&&states[position]==json)return;if(position+1<states.Count)states.RemoveRange(position+1,states.Count-position-1);states.Add(json);if(states.Count>100)states.RemoveAt(0);position=states.Count-1;}
 public JsonObject Undo()=>position>0?JsonNode.Parse(states[--position]).AsObject():null;
 public JsonObject Redo()=>position+1<states.Count?JsonNode.Parse(states[++position]).AsObject():null;
}
