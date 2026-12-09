using LaLlamaDelBosque.Models;
using LaLlamaDelBosque.Utils;

namespace LaLlamaDelBosque.Services;

public static class ShiftStore
{
    public static ScheduleModel Read() => JsonFile.ReadOrDefault("Schedules", new ScheduleModel());

    public static bool TryExit(Schedule schedule, TimeOnly time, DateTime now, out DateTime exit)
    {
        exit = schedule.FinishDate.Date + time.ToTimeSpan();
        return exit > schedule.CreatedDate && exit <= now;
    }

    public static int? WorkerId(Schedule schedule, IEnumerable<Worker> workers) =>
        schedule.WorkerId ?? workers.FirstOrDefault(worker => worker.Name.Equals(schedule.Name, StringComparison.OrdinalIgnoreCase))?.Id;
}
