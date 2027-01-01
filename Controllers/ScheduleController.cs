using LaLlamaDelBosque.Models;
using LaLlamaDelBosque.Services;
using LaLlamaDelBosque.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LaLlamaDelBosque.Controllers;

[Authorize, CashTransaction]
public class ScheduleController(TimeProvider timeProvider) : Controller
{
    private ScheduleModel? schedules;
    private CashRegisterModel? cash;
    private ScheduleModel Schedules => schedules ??= ShiftStore.Read();
    private CashRegisterModel Cash => cash ??= JsonFile.ReadOrDefault("CashRegister", new CashRegisterModel());
    private DateTime Now => timeProvider.GetLocalNow().DateTime;

    public IActionResult Index(DateTime? shiftDate) => RedirectToAction(nameof(Turn), new { shiftDate });
    [HttpGet]
    public IActionResult Hours(int? id, DateTime? from)
    {
        var first = from?.Date ?? Now.Date;
        ViewBag.Start = first;
        ViewBag.ScheduleId = id;
        return View(Schedules.Schedules.Where(s => s.CreatedDate < first.AddDays(7) && s.FinishDate >= first)
            .OrderBy(s => s.CreatedDate).ToList());
    }

    [HttpGet]
    public IActionResult Today(int? id, bool choose = false)
    {
        var now = Now;
        var shifts = Schedules.Schedules.Where(s => !s.IsCompleted && s.CreatedDate <= now
            && (s.FinishDate.Date >= now.Date || s.Id == id)
            && !Cash.CashClosings.Any(c => c.ScheduleId == s.Id))
            .OrderByDescending(s => s.FinishDate >= now).ThenBy(s => s.CreatedDate).ToList();
        var current = shifts.Where(s => s.FinishDate >= now).ToList();
        ViewBag.Selected = choose ? null : id.HasValue ? shifts.Find(s => s.Id == id)
            : current.Count == 1 ? current[0] : shifts.Count == 1 ? shifts[0] : null;
        ViewBag.Now = now;
        ViewBag.Exits = Cash.PendingShiftExits;
        return View(shifts);
    }


    [HttpGet]
    public IActionResult QuickMovement(string? section)
    {
        if(section is not ("sinpe" or "proveedores" or "premios"))
            return BadRequest();

        var candidates = QuickMovementShifts();
        if(candidates.Count == 1)
        {
            var shift = candidates[0];
            return RedirectToAction("Movements", "Note", new { shiftDate = shift.CreatedDate.ToString("yyyy-MM-dd"),
                scheduleId = shift.Id, section });
        }
        return RedirectToAction(nameof(Turn), "Schedule", new { quick = section }, "choose-quick-shift");
    }

    public IActionResult Turn(DateTime? shiftDate, string? quick)
    {
        var date = shiftDate?.Date ?? Now.Date;
        if(!ModelState.IsValid || !ValidDate(date))
            return BadRequest("La fecha seleccionada no es válida.");

        foreach(var schedule in Schedules.Schedules)
        {
            var closing = Cash.CashClosings.FirstOrDefault(close => close.ScheduleId == schedule.Id);
            if(closing?.ActualExit is DateTime exit)
            {
                schedule.IsCompleted = true;
                schedule.FinishDate = exit;
            }
        }

        ViewBag.Now = Now;
        if(quick is "sinpe" or "proveedores" or "premios")
        {
            ViewBag.QuickSection = quick;
            ViewBag.QuickShifts = QuickMovementShifts();
        }
        ViewBag.ShiftDate = date;
        ViewBag.CalendarSchedules = Schedules.Schedules.GroupBy(schedule => schedule.CreatedDate.Date)
            .ToDictionary(group => group.Key, group => group.OrderBy(schedule => schedule.CreatedDate).ToList());
        ViewBag.DailyClosings = Cash.CashClosings.Where(close => close.ShiftDate.Date == date)
            .OrderBy(close => close.ClosedAt).ToList();
        ViewBag.PendingExits = Cash.PendingShiftExits;
        ViewBag.Editable = Schedules.Schedules.Where(CanEdit).Select(schedule => schedule.Id).ToHashSet();
        ViewBag.DayNotes = (Cash.Notes ?? JsonFile.ReadOrDefault("Notes", new NoteModel()).Notes)
            .Where(note => note.ShiftDate.Date == date).ToList();
        var dayShifts = Schedules.Schedules.Where(schedule => schedule.CreatedDate.Date == date).ToList();
        var activeMovements = dayShifts.ToDictionary(shift => shift.Id, shift => new CashRegisterClose
        {
            Providers = Cash.ShiftProviders.GetValueOrDefault(shift.Id) ?? [],
            PrizePayments = (Cash.ShiftPrizes.GetValueOrDefault(shift.Id) ?? []).Sum(prize => prize.CashPaid)
        });
        ViewBag.ActiveMovements = activeMovements;
        ViewBag.DayPrizeDrafts = activeMovements.Values.Sum(draft => draft.PrizePayments);
        ViewBag.DayProviderDrafts = activeMovements.Values.SelectMany(draft => draft.Providers)
            .Concat(Cash.PendingProviders.GetValueOrDefault(date.ToString("yyyy-MM-dd")) ?? []).ToList();
        return View(Schedules.Schedules.Where(schedule => schedule.CreatedDate.Date == date)
            .OrderBy(schedule => schedule.CreatedDate));
    }

    [HttpGet]
    public IActionResult Create(DateTime? shiftDate, int? id)
    {
        var date = shiftDate?.Date ?? Now.Date;
        var existing = id.HasValue ? Schedules.Schedules.FirstOrDefault(schedule => schedule.Id == id) : null;
        if(id.HasValue && existing is null)
            return NotFound();
        if(existing is not null && !CanEdit(existing))
            return Conflict("El horario ya tiene una salida o movimientos de caja registrados.");
        date = existing?.CreatedDate.Date ?? date;
        if(!ModelState.IsValid || !ValidDate(date))
            return BadRequest("La fecha seleccionada no es válida.");
        return ShiftForm(existing ?? new Schedule { CreatedDate = date.AddHours(8), FinishDate = date.AddHours(16) });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Create(DateTime shiftDate, int? id, int? workerId, TimeOnly? startTime, TimeOnly? endTime)
    {
        var existing = id.HasValue ? Schedules.Schedules.FirstOrDefault(schedule => schedule.Id == id) : null;
        if(id.HasValue && existing is null)
            return NotFound();
        if(existing is not null && !CanEdit(existing))
            return Conflict("El horario ya tiene una salida o movimientos de caja registrados.");
        var date = existing?.CreatedDate.Date ?? shiftDate.Date;
        if(!ValidDate(date))
            return BadRequest("La fecha seleccionada no es válida.");

        var worker = ActiveWorkers().FirstOrDefault(item => item.Id == workerId);
        var start = date + (startTime?.ToTimeSpan() ?? TimeSpan.Zero);
        var end = date + (endTime?.ToTimeSpan() ?? TimeSpan.Zero);
        if(end < start)
            end = end.AddDays(1);
        if(worker is null)
            ModelState.AddModelError(nameof(Schedule.WorkerId), "Seleccione un colaborador activo.");
        if(!startTime.HasValue || !endTime.HasValue || start == end)
            ModelState.AddModelError(string.Empty, "Ingrese horas de entrada y salida distintas.");
        var proposed = new Schedule { Id = existing?.Id ?? 0, WorkerId = workerId,
            Name = worker?.Name ?? "", CreatedDate = start, FinishDate = end };
        if(ModelState.IsValid && Overlaps(proposed, existing?.Id))
            ModelState.AddModelError(string.Empty, "La persona ya tiene un horario que coincide con ese intervalo.");
        if(!ModelState.IsValid)
            return ShiftForm(proposed);

        if(existing is not null)
            Schedules.Schedules.Remove(existing);
        if(proposed.Id == 0) proposed.Id = NextId();
        Schedules.Schedules.Add(proposed);
        SaveSchedules();
        TempData["ScheduleSuccess"] = existing is null ? "Horario creado." : "Horario actualizado.";
        return Day(date);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Copy(DateTime sourceDate, DateTime targetDate)
    {
        if(!ModelState.IsValid || !ValidDate(sourceDate) || !ValidDate(targetDate) || sourceDate.Date == targetDate.Date)
            return BadRequest("Seleccione dos fechas diferentes.");
        var workers = ActiveWorkers();
        var day = Schedules.Schedules.Where(schedule => schedule.CreatedDate.Date == sourceDate.Date).ToList();
        var nextId = NextId();
        var copied = 0;
        foreach(var schedule in day)
        {
            var worker = workers.FirstOrDefault(item => item.Id == schedule.WorkerId ||
                (!schedule.WorkerId.HasValue && item.Name.Equals(schedule.Name, StringComparison.OrdinalIgnoreCase)));
            if(worker is null)
                continue;
            var start = targetDate.Date + schedule.CreatedDate.TimeOfDay;
            var end = targetDate.Date + (schedule.FinishDate.Date - schedule.CreatedDate.Date) + schedule.FinishDate.TimeOfDay;
            var proposed = new Schedule { Id = nextId, WorkerId = worker.Id, Name = worker.Name, CreatedDate = start, FinishDate = end };
            if(end <= start || Overlaps(proposed))
                continue;
            Schedules.Schedules.Add(proposed);
            nextId++;
            copied++;
        }
        if(copied > 0)
            SaveSchedules();
        TempData["ScheduleSuccess"] = $"Horarios copiados: {copied}. Omitidos por coincidencia, datos inválidos o colaborador inactivo: {day.Count - copied}.";
        return Day(targetDate);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Finish(int id, TimeOnly? exitTime, bool guided = false)
    {
        var schedule = Schedules.Schedules.FirstOrDefault(item => item.Id == id);
        if(schedule is null)
            return NotFound();
        if(schedule.IsCompleted || Cash.CashClosings.Any(close => close.ScheduleId == id))
            return Conflict("Este turno ya está cerrado.");
        if(!ModelState.IsValid || !exitTime.HasValue || !ShiftStore.TryExit(schedule, exitTime.Value, Now, out var exit))
        {
            TempData["ScheduleError"] = "La salida debe ser posterior a la entrada y hasta la hora actual, en la fecha de salida programada.";
            if(guided) return RedirectToAction(nameof(Today), new { id });
            return Day(schedule.CreatedDate);
        }

        Cash.PendingShiftExits[id] = exit;
        JsonFile.WriteAtomically("CashRegister", Cash);
        return RedirectToAction("Index", "Note", new { shiftDate = schedule.CreatedDate.ToString("yyyy-MM-dd"), scheduleId = id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Delete(int id)
    {
        var schedule = Schedules.Schedules.FirstOrDefault(item => item.Id == id);
        if(schedule is null)
            return NotFound();
        if(!CanEdit(schedule))
            return Conflict("El horario ya tiene una salida o movimientos de caja registrados.");
        Schedules.Schedules.Remove(schedule);
        SaveSchedules();
        return Day(schedule.CreatedDate);
    }

    private List<Schedule> QuickMovementShifts()
    {
        var now = Now;
        var closed = Cash.CashClosings.Select(close => close.ScheduleId).ToHashSet();
        var eligible = Schedules.Schedules.Where(shift => !shift.IsCompleted && !closed.Contains(shift.Id)
            && shift.CreatedDate <= now && shift.FinishDate.Date >= now.Date).OrderBy(shift => shift.CreatedDate).ToList();
        var inProgress = eligible.Where(shift => shift.FinishDate >= now).ToList();
        return inProgress.Count > 0 ? inProgress : eligible;
    }

    private IActionResult ShiftForm(Schedule schedule)
    {
        ViewBag.Workers = ActiveWorkers();
        return View(nameof(Create), schedule);
    }

    private bool CanEdit(Schedule schedule) => !schedule.IsCompleted && !Cash.PendingShiftExits.ContainsKey(schedule.Id)
        && !Cash.CashClosings.Any(close => close.ScheduleId == schedule.Id)
        && !(Cash.Notes?.Any(note => note.ScheduleId == schedule.Id) ?? false)
        && !(Cash.ShiftProviders.GetValueOrDefault(schedule.Id)?.Count > 0)
        && !(Cash.ShiftPrizes.GetValueOrDefault(schedule.Id)?.Count > 0);

    private bool Overlaps(Schedule candidate, int? except = null) => Schedules.Schedules.Any(schedule => schedule.Id != except
        && (schedule.WorkerId == candidate.WorkerId || (!schedule.WorkerId.HasValue && schedule.Name == candidate.Name))
        && schedule.CreatedDate < candidate.FinishDate && schedule.FinishDate > candidate.CreatedDate);

    private IActionResult Day(DateTime date) => RedirectToAction(nameof(Turn), new { shiftDate = date.ToString("yyyy-MM-dd") });
    private int NextId() => Schedules.Schedules.Select(schedule => schedule.Id).DefaultIfEmpty().Max() + 1;
    private void SaveSchedules() => JsonFile.WriteAtomically("Schedules", Schedules);
    private static bool ValidDate(DateTime date) => date.Year is > 1 and < 9999;
    private static List<Worker> ActiveWorkers() => WorkerCatalog.Read().Workers.Where(worker => worker.IsActive).OrderBy(worker => worker.Name).ToList();
}
