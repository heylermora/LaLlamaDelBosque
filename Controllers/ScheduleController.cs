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

    public IActionResult Index(DateTime? shiftDate) => RedirectToAction(nameof(Calendar), new { shiftDate });

    [HttpGet]
    public IActionResult QuickMovement(string? section)
    {
        if(section is not ("sinpe" or "proveedores" or "premios" or "movimientos"))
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

    public IActionResult Calendar(DateTime? shiftDate) => SchedulePage(nameof(Calendar), shiftDate);

    public IActionResult Summary(DateTime? shiftDate) => SchedulePage(nameof(Summary), shiftDate);

    public IActionResult Turn(DateTime? shiftDate, string? quick) => SchedulePage(nameof(Turn), shiftDate, quick);

    private IActionResult SchedulePage(string page, DateTime? shiftDate, string? quick = null)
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
        if(quick is "sinpe" or "proveedores" or "premios" or "movimientos")
        {
            ViewBag.QuickSection = quick;
            ViewBag.QuickShifts = QuickMovementShifts();
        }
        ViewBag.ShiftDate = date;
        if(page == nameof(Calendar))
        {
            ViewBag.CalendarSchedules = Schedules.Schedules.GroupBy(schedule => schedule.CreatedDate.Date)
                .ToDictionary(group => group.Key, group => group.OrderBy(schedule => schedule.CreatedDate).ToList());
            return View(page);
        }
        var dayShifts = Schedules.Schedules.Where(schedule => schedule.CreatedDate.Date == date)
            .OrderBy(schedule => schedule.CreatedDate).ToList();
        ViewBag.DailyClosings = Cash.CashClosings.Where(close => close.ShiftDate.Date == date)
            .OrderBy(close => close.ClosedAt).ToList();
        if(page == nameof(Turn))
        {
            ViewBag.PendingExits = Cash.PendingShiftExits;
            ViewBag.Editable = dayShifts.Where(CanEdit).Select(schedule => schedule.Id).ToHashSet();
            return View(page, dayShifts);
        }
        ViewBag.DayNotes = (Cash.Notes ?? JsonFile.ReadOrDefault("Notes", new NoteModel()).Notes)
            .Where(note => note.ShiftDate.Date == date).ToList();
        var activeMovements = dayShifts.ToDictionary(shift => shift.Id, shift => new CashRegisterClose
        {
            Providers = Cash.ShiftProviders.GetValueOrDefault(shift.Id) ?? [],
            Prizes = Cash.ShiftPrizes.GetValueOrDefault(shift.Id) ?? [],
            PrizePayments = (Cash.ShiftPrizes.GetValueOrDefault(shift.Id) ?? []).Sum(prize => prize.CashPaid)
        });
        ViewBag.ActiveMovements = activeMovements;
        ViewBag.DayPrizeDrafts = activeMovements.Values.Sum(draft => draft.PrizePayments);
        var unassigned = Cash.PendingProviders.GetValueOrDefault(date.ToString("yyyy-MM-dd")) ?? [];
        ViewBag.UnassignedProviders = unassigned;
        ViewBag.DayProviderDrafts = activeMovements.Values.SelectMany(draft => draft.Providers)
            .Concat(unassigned).ToList();
        return View(page, dayShifts);
    }

    [HttpGet]
    public IActionResult Create(DateTime? shiftDate, int? id)
    {
        var date = shiftDate?.Date ?? Now.Date;
        var existing = id.HasValue ? Schedules.Schedules.FirstOrDefault(schedule => schedule.Id == id) : null;
        if(id.HasValue && existing is null)
            return NotFound();
        if(existing is not null && !CanEdit(existing))
            return Conflict("El turno ya está cerrado.");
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
            return Conflict("El turno ya está cerrado.");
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
        if(existing is not null && Cash.PendingShiftExits.TryGetValue(existing.Id, out var exit)
            && (!ShiftStore.TryExit(proposed, TimeOnly.FromDateTime(exit), Now, out var adjusted) || adjusted != exit))
            ModelState.AddModelError(string.Empty, $"El horario debe ser compatible con la salida registrada el {exit:dd/MM HH:mm}.");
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
    public IActionResult Copy(DateTime sourceDate, DateTime targetDate, DateTime? endDate)
    {
        var last = (endDate ?? targetDate).Date;
        if(!ModelState.IsValid || !ValidDate(sourceDate) || !ValidDate(targetDate) || !ValidDate(last)
            || last < targetDate.Date || (last - targetDate.Date).Days >= 366)
            return BadRequest("Seleccione un período de 1 a 366 días.");
        var workers = ActiveWorkers();
        var day = Schedules.Schedules.Where(schedule => schedule.CreatedDate.Date == sourceDate.Date).ToList();
        var nextId = NextId();
        var copied = 0;
        var attempted = 0;
        for(var date = targetDate.Date; date <= last; date = date.AddDays(1))
        {
            if(date == sourceDate.Date) continue;
            attempted += day.Count;
            foreach(var schedule in day)
            {
                var worker = workers.FirstOrDefault(item => item.Id == schedule.WorkerId ||
                    (!schedule.WorkerId.HasValue && item.Name.Equals(schedule.Name, StringComparison.OrdinalIgnoreCase)));
                if(worker is null)
                    continue;
                var start = date + schedule.CreatedDate.TimeOfDay;
                var end = date + (schedule.FinishDate.Date - schedule.CreatedDate.Date) + schedule.FinishDate.TimeOfDay;
                var proposed = new Schedule { Id = nextId, WorkerId = worker.Id, Name = worker.Name, CreatedDate = start, FinishDate = end };
                if(end <= start || Overlaps(proposed))
                    continue;
                Schedules.Schedules.Add(proposed);
                nextId++;
                copied++;
            }
        }
        if(copied > 0)
            SaveSchedules();
        TempData["ScheduleSuccess"] = $"Horarios copiados: {copied}. Omitidos por coincidencia, datos inválidos o colaborador inactivo: {attempted - copied}.";
        return RedirectToAction(nameof(Calendar), new { shiftDate = targetDate.ToString("yyyy-MM-dd") });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Finish(int id, TimeOnly? exitTime)
    {
        var schedule = Schedules.Schedules.FirstOrDefault(item => item.Id == id);
        if(schedule is null)
            return NotFound();
        if(schedule.IsCompleted || Cash.CashClosings.Any(close => close.ScheduleId == id))
            return Conflict("Este turno ya está cerrado.");
        if(!ModelState.IsValid || !exitTime.HasValue || !ShiftStore.TryExit(schedule, exitTime.Value, Now, out var exit))
        {
            TempData["ScheduleError"] = "La salida debe ser posterior a la entrada y hasta la hora actual, en la fecha de salida programada.";
            return Day(schedule.CreatedDate);
        }

        Cash.PendingShiftExits[id] = exit;
        JsonFile.WriteAtomically("CashRegister", Cash);
        return RedirectToAction("Index", "Note", new { shiftDate = schedule.CreatedDate.ToString("yyyy-MM-dd"), scheduleId = id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Delete(int id, bool confirmed = false)
    {
        var schedule = Schedules.Schedules.FirstOrDefault(item => item.Id == id);
        if(schedule is null)
            return NotFound();
        if(!CanEdit(schedule))
            return Conflict("El turno ya está cerrado.");
        if(!confirmed)
            return BadRequest("Confirme la eliminación del turno y sus registros.");

        if(HasRecords(id))
        {
            Cash.Notes?.RemoveAll(note => note.ScheduleId == id);
            Cash.ShiftProviders.Remove(id);
            Cash.ShiftPrizes.Remove(id);
            Cash.PendingShiftExits.Remove(id);
            JsonFile.WriteAtomically("CashRegister", Cash);
        }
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
        ViewBag.HasRecords = schedule.Id > 0 && HasRecords(schedule.Id);
        ViewBag.Workers = ActiveWorkers();
        return View(nameof(Create), schedule);
    }

    private bool CanEdit(Schedule schedule) => !schedule.IsCompleted
        && !Cash.CashClosings.Any(close => close.ScheduleId == schedule.Id);

    private bool HasRecords(int id) => Cash.PendingShiftExits.ContainsKey(id)
        || Cash.Notes?.Any(note => note.ScheduleId == id) == true
        || Cash.ShiftProviders.ContainsKey(id)
        || Cash.ShiftPrizes.ContainsKey(id);

    private bool Overlaps(Schedule candidate, int? except = null) => Schedules.Schedules.Any(schedule => schedule.Id != except
        && (schedule.WorkerId == candidate.WorkerId || (!schedule.WorkerId.HasValue && schedule.Name == candidate.Name))
        && schedule.CreatedDate < candidate.FinishDate && schedule.FinishDate > candidate.CreatedDate);

    private IActionResult Day(DateTime date) => RedirectToAction(nameof(Turn), new { shiftDate = date.ToString("yyyy-MM-dd") });
    private int NextId() => Schedules.Schedules.Select(schedule => schedule.Id).DefaultIfEmpty().Max() + 1;
    private void SaveSchedules() => JsonFile.WriteAtomically("Schedules", Schedules);
    private static bool ValidDate(DateTime date) => date.Year is > 1 and < 9999;
    private static List<Worker> ActiveWorkers() => WorkerCatalog.Read().Workers.Where(worker => worker.IsActive).OrderBy(worker => worker.Name).ToList();
}
