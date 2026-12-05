namespace JibbersGraphics;

// Retain the first baseline until successful restoration. Failed properties are isolated.
internal sealed class GraphicsOverrides {
    sealed record Entry(Func<bool> Alive, Action Restore);
    readonly Dictionary<string, Entry> entries = new();
    internal int Count => entries.Count;
    internal void Apply<T>(string key, Func<bool> alive, Func<T> read, Action<T> write, Func<T,T> limit) {
        var current = read();
        var target = limit(current);
        if (!entries.ContainsKey(key)) entries.Add(key, new Entry(alive, () => {
            if (!EqualityComparer<T>.Default.Equals(read(), current)) write(current);
            if (!EqualityComparer<T>.Default.Equals(read(), current)) throw new InvalidOperationException("Restore readback mismatch");
        }));
        if (!EqualityComparer<T>.Default.Equals(current,target)) write(target);
        if (!EqualityComparer<T>.Default.Equals(read(),target)) throw new InvalidOperationException("Apply readback mismatch");
    }
    internal void Prune() {
        foreach (var pair in entries.ToArray()) if (!pair.Value.Alive()) entries.Remove(pair.Key);
    }
    internal void Restore(Action<string,Exception> failure) {
        foreach (var pair in entries.Reverse().ToArray()) {
            try {
                if (pair.Value.Alive()) pair.Value.Restore();
                entries.Remove(pair.Key);
            } catch (Exception e) { failure(pair.Key,e); }
        }
    }
}
