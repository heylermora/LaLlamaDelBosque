using LaLlamaDelBosque.Models;
using LaLlamaDelBosque.Utils;

namespace LaLlamaDelBosque.Services;

public static class ShiftStore
{
    public static ScheduleModel Read() => JsonFile.ReadOrDefault("Schedules", new ScheduleModel());

    public static string CurrentNames(DateTime now)
    {
        var shifts = Read().Schedules.Where(s => !s.IsCompleted && s.CreatedDate <= now && now < s.FinishDate)
            .OrderBy(s => s.CreatedDate).ToList();
        if(shifts.Count == 0)
            return "";

        var cash = JsonFile.ReadOrDefault("CashRegister", new CashRegisterModel());
        var closed = cash.CashClosings.Select(c => c.ScheduleId).ToHashSet();
        return string.Join(", ", shifts.Where(s => !closed.Contains(s.Id))
            .Select(s => s.Name.Trim()).Where(name => name.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
    }

    public static bool TryExit(Schedule schedule, TimeOnly time, DateTime now, out DateTime exit)
    {
        var start = schedule.CreatedDate;
        var sameDayExit = start.Date + time.ToTimeSpan();
        exit = schedule.FinishDate.Date > start.Date && sameDayExit < start
            ? sameDayExit.AddDays(1) : sameDayExit;
        return exit > start && exit <= now;
    }

    public static int? WorkerId(Schedule schedule, IEnumerable<Worker> workers) =>
        schedule.WorkerId ?? workers.FirstOrDefault(worker => worker.Name.Equals(schedule.Name, StringComparison.OrdinalIgnoreCase))?.Id;
}
