namespace Tracker.Shared;

public record Goal(long Id, string Name, decimal Target, string Unit, string Repeat, DateOnly StartDate, string Color = "#37D297");
public record GoalInput(string Name, decimal Target, string Unit, string Repeat, DateOnly StartDate, string Color = "#37D297");
public record EntryInput(long GoalId, DateOnly Date, decimal Amount);
public record Stat(long Id, string Name, string Unit, decimal Target, decimal Actual, decimal Progress, string Color = "#37D297");
public record Stats(DateOnly From, DateOnly To, string Period, List<Stat> Rows);
public record ActivityDay(DateOnly Date, decimal Progress);

public sealed class TrackerClient
{
    readonly LocalTracker localStore = new();
    public Task<List<Goal>> Goals() => localStore.Goals();
    public Task<Stats> Stats(string period, DateOnly date) => localStore.Stats(period,date);
    public Task Add(GoalInput goal) => localStore.Add(goal);
    public Task Entry(EntryInput entry) => localStore.Entry(entry);
    public Task Copy(long id, DateOnly date) => localStore.Copy(id,date);
    public Task Delete(long id) => localStore.Delete(id);
    public Task CopyDay(DateOnly source, DateOnly destination) => localStore.CopyDay(source,destination);
    public Task<List<EntryInput>> History(long id) => localStore.History(id);
    public Task<List<ActivityDay>> Activity(int year) => localStore.Activity(year);
}
