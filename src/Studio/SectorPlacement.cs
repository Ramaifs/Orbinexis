namespace Studio;
public static class SectorPlacement {
 public static IReadOnlyList<int> Order(int count,int from,int target) {
  var order=Enumerable.Range(0,count).ToList();
  if(from<=0||target<=0||from>=count||target>=count)return order;
  order.RemoveAt(from);order.Insert(target,from);return order;
 }
}
