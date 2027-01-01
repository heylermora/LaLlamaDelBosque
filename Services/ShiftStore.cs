using LaLlamaDelBosque.Models;
using LaLlamaDelBosque.Utils;

namespace LaLlamaDelBosque.Services;

public static class ShiftStore
{
    public static ScheduleModel Read() => JsonFile.ReadOrDefault("Schedules", new ScheduleModel());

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
