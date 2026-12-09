using System.Text.Json;

namespace Tracker.Shared;

public sealed class LocalTracker(string? storagePath = null)
{
    public sealed class Data { public List<Goal> Goals { get; set; } = []; public List<EntryInput> Entries { get; set; } = []; public List<CopyInputRecord> Copies { get; set; } = []; }
    public sealed record CopyInputRecord(long GoalId, DateOnly Date);
    static readonly SemaphoreSlim gate = new(1,1);
    string PathName { get { var path=storagePath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArtemTracker", "tracker.json"); Directory.CreateDirectory(Path.GetDirectoryName(path)!); return path; } }
    async Task<Data> Read() => File.Exists(PathName) ? JsonSerializer.Deserialize<Data>(await File.ReadAllTextAsync(PathName)) ?? new() : new();
    async Task Save(Data data) { var temp = PathName + ".tmp"; await File.WriteAllTextAsync(temp,JsonSerializer.Serialize(data)); File.Move(temp,PathName,true); }
    public async Task<List<Goal>> Goals() { await gate.WaitAsync(); try { return (await Read()).Goals.OrderByDescending(g=>g.Id).ToList(); } finally { gate.Release(); } }
    public async Task Add(GoalInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Name) || input.Target<=0) throw new ArgumentException("Введите название и положительную цель");
        if(!System.Text.RegularExpressions.Regex.IsMatch(input.Color ?? "", "^#[0-9A-Fa-f]{6}$")) throw new ArgumentException("Укажи цвет в формате #RRGGBB");
        await gate.WaitAsync(); try { var data=await Read(); data.Goals.Add(new(data.Goals.Count==0?1:data.Goals.Max(g=>g.Id)+1,input.Name.Trim(),input.Target,input.Unit,input.Repeat,input.StartDate,input.Color ?? "#37D297")); await Save(data); } finally { gate.Release(); }
    }
    public async Task Entry(EntryInput entry)
    {
        if (entry.Amount<0) throw new ArgumentException("Результат не может быть отрицательным");
        await gate.WaitAsync(); try { var data=await Read(); var goal=data.Goals.FirstOrDefault(g=>g.Id==entry.GoalId) ?? throw new ArgumentException("Цель не найдена"); if (!Due(goal,entry.Date,data.Copies)) throw new ArgumentException("Цель не запланирована на этот день"); data.Entries.RemoveAll(e=>e.GoalId==entry.GoalId && e.Date==entry.Date); data.Entries.Add(entry); await Save(data); } finally { gate.Release(); }
    }
    public async Task Copy(long id,DateOnly date)
    {
        await gate.WaitAsync(); try { var data=await Read(); var goal=data.Goals.First(g=>g.Id==id); if (date<goal.StartDate) throw new ArgumentException("Дата раньше начала цели"); if (!Due(goal,date,data.Copies)) { data.Copies.Add(new(id,date)); await Save(data); } } finally { gate.Release(); }
    }
    public async Task CopyDay(DateOnly source,DateOnly destination)
    {
        if(source==destination) return;
        await gate.WaitAsync(); try
        {
            var data=await Read(); var changed=false;
            foreach(var goal in data.Goals.Where(g=>Due(g,source,data.Copies) && destination>=g.StartDate))
                if(!Due(goal,destination,data.Copies)) { data.Copies.Add(new(goal.Id,destination)); changed=true; }
            if(changed) await Save(data);
        } finally { gate.Release(); }
    }
    public async Task<List<EntryInput>> History(long goalId)
    {
        await gate.WaitAsync(); try { return (await Read()).Entries.Where(e=>e.GoalId==goalId).OrderByDescending(e=>e.Date).ToList(); } finally { gate.Release(); }
    }
    public async Task<List<ActivityDay>> Activity(int year)
    {
        await gate.WaitAsync(); try
        {
            var data=await Read(); var result=new List<ActivityDay>();
            for(var day=new DateOnly(year,1,1);day.Year==year;day=day.AddDays(1))
            {
                var due=data.Goals.Where(g=>Due(g,day,data.Copies)).ToList();
                var target=due.Sum(g=>g.Target);
                var done=due.Sum(g=>Math.Min(g.Target,data.Entries.FirstOrDefault(e=>e.GoalId==g.Id && e.Date==day)?.Amount ?? 0));
                result.Add(new(day,target>0?Math.Round(done/target*100,1):0));
            }
            return result;
        } finally { gate.Release(); }
    }
    public async Task Delete(long id)
    {
        await gate.WaitAsync(); try { var data=await Read(); data.Goals.RemoveAll(g=>g.Id==id); data.Entries.RemoveAll(e=>e.GoalId==id); data.Copies.RemoveAll(e=>e.GoalId==id); await Save(data); } finally { gate.Release(); }
    }
    public static bool Due(Goal goal, DateOnly date, IReadOnlyCollection<CopyInputRecord>? copies=null)
    {
        if (date<goal.StartDate) return false;
        if (copies?.Any(c=>c.GoalId==goal.Id && c.Date==date)==true) return true;
        if(goal.Repeat.StartsWith("weekdays:",StringComparison.Ordinal)) return goal.Repeat[9..].Split(',').Any(x=>int.TryParse(x,out var day) && day==(int)date.DayOfWeek);
        return goal.Repeat switch { "daily"=>true, "weekly"=>date.DayOfWeek==goal.StartDate.DayOfWeek, "monthly"=>date.Day==Math.Min(goal.StartDate.Day,DateTime.DaysInMonth(date.Year,date.Month)), _=>date==goal.StartDate };
    }
    public async Task<Stats> Stats(string period,DateOnly date)
    {
        await gate.WaitAsync(); try
        {
            var data=await Read(); var monday=date.AddDays(-((int)date.DayOfWeek+6)%7);
            var first=data.Goals.Count==0?date:data.Goals.Min(g=>g.StartDate);
            var (from,to)=period switch { "week"=>(monday,monday.AddDays(7)), "month"=>(new DateOnly(date.Year,date.Month,1),new DateOnly(date.Year,date.Month,1).AddMonths(1)), "year"=>(new DateOnly(date.Year,1,1),new DateOnly(date.Year+1,1,1)), "all"=>(first,DateOnly.FromDateTime(DateTime.Today).AddDays(1)), _=>(date,date.AddDays(1)) };
            var rows=new List<Stat>();
            foreach(var goal in data.Goals.Where(g=>g.StartDate<to))
            {
                var count=0;
                for(var day=from;day<to;day=day.AddDays(1)) if(Due(goal,day,data.Copies)) count++;
                var target=goal.Target*count; var actual=data.Entries.Where(e=>e.GoalId==goal.Id && e.Date>=from && e.Date<to).Sum(e=>e.Amount);
                if (count>0 || actual>0) rows.Add(new(goal.Id,goal.Name,goal.Unit,target,actual,target>0?Math.Round(actual/target*100,1):0,goal.Color));
            }
            var grouped=rows.GroupBy(r=>(r.Name,r.Unit),StringTupleComparer.Instance).Select(g=>new Stat(g.First().Id,g.Key.Name,g.Key.Unit,g.Sum(x=>x.Target),g.Sum(x=>x.Actual),g.Sum(x=>x.Target)>0?Math.Round(g.Sum(x=>x.Actual)/g.Sum(x=>x.Target)*100,1):0,g.First().Color)).OrderBy(r=>r.Name).ToList();
            return new(from,to,period,grouped);
        } finally { gate.Release(); }
    }
    sealed class StringTupleComparer : IEqualityComparer<(string Name,string Unit)>
    {
        public static readonly StringTupleComparer Instance=new();
        public bool Equals((string Name,string Unit) x,(string Name,string Unit) y)=>string.Equals(x.Name,y.Name,StringComparison.OrdinalIgnoreCase) && x.Unit==y.Unit;
        public int GetHashCode((string Name,string Unit) x)=>HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(x.Name),x.Unit);
    }
}
