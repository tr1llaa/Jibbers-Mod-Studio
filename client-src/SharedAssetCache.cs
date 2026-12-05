namespace MultiplayerProtocol;
// Main-thread-only ownership cache. Only unused entries can be evicted.
public sealed class SharedAssetCache<T> where T:class {
    sealed class Entry {
        public T Value; public long Cost,Used; public int Refs;
        public Entry(T value,long cost,long used){Value=value;Cost=cost;Used=used;Refs=1;}
    }
    readonly Dictionary<string,Entry> entries=new();
    readonly long budget; readonly int countLimit; readonly Action<T> dispose;
    long clock,total;
    public SharedAssetCache(long budget,int countLimit,Action<T> dispose){this.budget=budget;this.countLimit=countLimit;this.dispose=dispose;}
    public int Count=>entries.Count;
    public long Cost=>total;
    public T? Acquire(string key){
        if(!entries.TryGetValue(key,out var e))return null;
        e.Refs++;e.Used=++clock;return e.Value;
    }
    public void Add(string key,T value,long cost){
        if(cost<0||entries.ContainsKey(key))throw new ArgumentException("Invalid cache insertion");
        entries.Add(key,new(value,cost,++clock));total+=cost;Trim();
    }
    public void Release(string key){
        if(!entries.TryGetValue(key,out var e)||e.Refs<=0)throw new InvalidOperationException("Unbalanced asset release");
        e.Refs--;e.Used=++clock;Trim();
    }
    public void Trim(bool allUnused=false){
        while(allUnused||total>budget||entries.Count>countLimit){
            var next=entries.Where(x=>x.Value.Refs==0).OrderBy(x=>x.Value.Used).FirstOrDefault();
            if(next.Value==null)break;
            entries.Remove(next.Key);total-=next.Value.Cost;dispose(next.Value.Value);
        }
    }
}
