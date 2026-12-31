/* File Name: ChangeList | Creator: VDM | Associated Files: SettingsWindow, Settings, DownloadQueue | Exposed Vars: Items, Draft | Exposed Funcs: Put, PutLast, Set, Drop, Commit | Desc: The list of pending settings changes. The draft is always the live settings plus every line still in the list. */
using System.Collections.ObjectModel;
using VDM.Engine;

namespace VDM.App;

public sealed record Change(string Key, string Text, Func<Settings, bool> Apply, string? Under = null); // false means it no longer fits

public sealed class ChangeList(DownloadQueue queue)
{
    public ObservableCollection<Change> Items { get; } = [];

    public Settings Draft { get; private set; } = queue.Peek();

    void Replay()
    {
        var draft = queue.Peek();

        foreach (var change in Items.ToList()) if (!change.Apply(draft)) Items.Remove(change); // in: each line, out: misfits dropped
        Draft = draft;
    }

    public void Put(Change change)
    {
        var old = Items.FirstOrDefault(c => c.Key == change.Key);

        if (old != null) Items[Items.IndexOf(old)] = change; else Items.Add(change); // one line per setting
        Replay();
    }

    public void PutLast(Change change)
    {
        var old = Items.FirstOrDefault(c => c.Key == change.Key);
        var kids = Items.Where(c => c.Under == change.Key).ToList();

        if (old != null) Items.Remove(old);
        kids.ForEach(k => Items.Remove(k)); // new sub-folders follow their parent
        Items.Add(old == null ? change : change with { Apply = s => old.Apply(s) && change.Apply(s) });
        kids.ForEach(Items.Add);
        Replay();
    }

    public void Drop(string key)
    {
        if (Items.FirstOrDefault(c => c.Key == key) is { } change) Items.Remove(change);
        Replay();
    }

    public void Set<T>(string name, Func<Settings, T> read, Action<Settings, T> write, T value, Func<T, string> say)
    {
        T was = read(queue.Peek());

        if (Equals(was, value)) Drop(name); // back where it started
        else Put(new Change(name, $"{name}: {say(was)} to {say(value)}", s => { write(s, value); return true; }));
    }

    public void Commit() => queue.Change(s => { foreach (var change in Items) change.Apply(s); }); // in: each line, out: all live
}
