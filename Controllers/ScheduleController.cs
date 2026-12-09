using LaLlamaDelBosque.Services;
using LaLlamaDelBosque.Models;
using LaLlamaDelBosque.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace LaLlamaDelBosque.Controllers
{
    [Authorize, CashCreditTransaction]
    public class ScheduleController: Controller
    {
        private static readonly SemaphoreSlim ScheduleLock = new(1);
        private ScheduleModel _schedules = null!;
        private readonly TimeProvider _timeProvider;

        public ScheduleController(TimeProvider timeProvider)
        {
            _timeProvider = timeProvider;
        }

        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            await ScheduleLock.WaitAsync(HttpContext.RequestAborted);
            try
            {
                _schedules = JsonFile.ReadOrDefault("Schedules", new ScheduleModel());
                await next();
            }
            finally
            {
                ScheduleLock.Release();
            }
        }

        // GET: Schedule
        public ActionResult Index()
        {
            _schedules.Schedules = _schedules.Schedules.OrderBy(s => s.CreatedDate).ToList();
            ViewData["ScheduleMessage"] = GetMessage(_schedules.Schedules);
            return View(_schedules.Schedules);
        }

        // GET: Schedule/Turn
        public ActionResult Turn(DateTime? shiftDate)
        {
            var selectedDate = shiftDate?.Date ?? _timeProvider.GetLocalNow().Date;
            if(!ModelState.IsValid || selectedDate.Year <= 1 || selectedDate.Year >= 9999)
                return BadRequest("La fecha seleccionada no es válida.");

            var schedules = _schedules.Schedules.Where(schedule => schedule.CreatedDate.Date == selectedDate);
            ViewBag.Now = _timeProvider.GetLocalNow().DateTime;
            ViewBag.ShiftDate = selectedDate.ToString("yyyy-MM-dd");
            var cashRegister = JsonFile.ReadOrDefault("CashRegister", new CashRegisterModel());
            ViewBag.DailyClosings = cashRegister.CashClosings
                .Where(close => close.ShiftDate.Date == selectedDate)
                .OrderBy(close => close.ClosedAt == default ? close.ShiftDate : close.ClosedAt)
                .ToList();
            ViewBag.ClosingCounts = cashRegister.CashClosings
                .GroupBy(close => close.ShiftDate.Date)
                .ToDictionary(group => group.Key, group => group.Count());
            return View(schedules.OrderBy(s => s.CreatedDate));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Finish(int id, DateTime? finishedAt)
        {
            var schedule = _schedules.Schedules.FirstOrDefault(item => item.Id == id);
            if(schedule is null)
                return NotFound();

            var now = _timeProvider.GetLocalNow().DateTime;
            var lastShiftDay = schedule.FinishDate.Date > schedule.CreatedDate.Date
                ? schedule.FinishDate.Date : schedule.CreatedDate.Date;
            if(schedule.IsCompleted)
                TempData["ScheduleError"] = "Este turno ya está finalizado.";
            else if(!ModelState.IsValid || !finishedAt.HasValue || finishedAt.Value <= schedule.CreatedDate || finishedAt.Value > now
                || finishedAt.Value.Date > lastShiftDay)
                TempData["ScheduleError"] = "Ingrese la salida real después de la entrada, dentro de las fechas del horario y hasta la hora actual.";
            else
            {
                schedule.IsCompleted = true;
                schedule.FinishDate = finishedAt.Value;
                SetSchedules(_schedules);
                TempData["ScheduleSuccess"] = "Turno finalizado.";
            }
            return RedirectToAction(nameof(Turn), new { shiftDate = schedule.CreatedDate.ToString("yyyy-MM-dd") });
        }

        [HttpGet]
        public ActionResult Create()
        {
            ViewData["Names"] = GetWorkers();
            var today = _timeProvider.GetLocalNow().Date;
            return View(new Schedule { CreatedDate = today.AddHours(8), FinishDate = today.AddHours(20) });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Create(int? workerId, DateTime? createdDate, DateTime? finishDate)
        {
            var workers = GetWorkers();
            var worker = workers.FirstOrDefault(item => item.Id == workerId);
            var schedule = new Schedule
            {
                Name = worker?.Name ?? "",
                WorkerId = workerId,
                CreatedDate = createdDate.GetValueOrDefault(),
                FinishDate = finishDate.GetValueOrDefault()
            };

            if(worker is null)
                ModelState.AddModelError(nameof(Schedule.WorkerId), "Seleccione una persona de la lista.");
            ValidateDates(createdDate, finishDate);
            if(!ModelState.IsValid)
            {
                ViewData["Names"] = workers;
                return View(schedule);
            }

            schedule.Id = _schedules.Schedules.Count == 0 ? 1 : _schedules.Schedules.Max(item => item.Id) + 1;
            _schedules.Schedules.Add(schedule);
            SetSchedules(_schedules);
            TempData["ScheduleSuccess"] = "Horario creado.";
            return RedirectToAction(nameof(Index));
        }

        // GET: Schedule/Details/5
        public ActionResult Details(int id)
        {
            if(!_schedules.Schedules.Any(item => item.Id == id))
                return NotFound();
            TempData["Id"] = id;
            TempData["Method"] = "Details";
            return RedirectToAction("Index");
        }

        // GET: Schedule/Edit/5
        public ActionResult Edit(int id)
        {
            if(!_schedules.Schedules.Any(item => item.Id == id))
                return NotFound();
            TempData["Id"] = id;
            TempData["Method"] = "Edit";
            return RedirectToAction(nameof(Index));
        }

        // POST: Schedule/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Edit(int id, DateTime? createdDate, DateTime? finishDate)
        {
            var schedule = _schedules.Schedules.FirstOrDefault(item => item.Id == id);
            if(schedule is null)
                return NotFound();

            ValidateDates(createdDate, finishDate);
            if(schedule.IsCompleted && finishDate > _timeProvider.GetLocalNow().DateTime)
                ModelState.AddModelError(nameof(Schedule.FinishDate), "La salida de un turno terminado no puede estar en el futuro.");
            if(!ModelState.IsValid)
            {
                ViewData["SchedulePanel"] = "Edit";
                ViewData["ScheduleId"] = id;
                var ordered = _schedules.Schedules.OrderBy(item => item.CreatedDate).ToList();
                ViewData["ScheduleMessage"] = GetMessage(ordered);
                return View(nameof(Index), ordered);
            }

            schedule.CreatedDate = createdDate!.Value;
            schedule.FinishDate = finishDate!.Value;
            SetSchedules(_schedules);
            TempData["ScheduleSuccess"] = "Horario actualizado.";
            return RedirectToAction(nameof(Index));
        }

        // GET: Schedule/Delete/5
        public ActionResult Delete(int id)
        {
            if(!_schedules.Schedules.Any(item => item.Id == id))
                return NotFound();
            TempData["Id"] = id;
            TempData["Method"] = "Delete";
            return RedirectToAction("Index");
        }

        // POST: Schedule/Delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Delete(string id)
        {
            if(!int.TryParse(id, out var scheduleId))
                return BadRequest();
            var schedule = _schedules.Schedules.FirstOrDefault(item => item.Id == scheduleId);
            if(schedule is null)
                return NotFound();

            _schedules.Schedules.Remove(schedule);
            SetSchedules(_schedules);
            TempData["ScheduleSuccess"] = "Horario eliminado.";
            return RedirectToAction(nameof(Index));
        }

        private void ValidateDates(DateTime? createdDate, DateTime? finishDate)
        {
            if(!createdDate.HasValue)
                ModelState.AddModelError(nameof(Schedule.CreatedDate), "Ingrese la fecha y hora de entrada.");
            if(!finishDate.HasValue || finishDate <= createdDate)
                ModelState.AddModelError(nameof(Schedule.FinishDate), "La salida debe ser posterior a la entrada.");
        }

        private static List<Worker> GetWorkers() =>
            WorkerCatalog.Read().Workers.Where(worker => worker.IsActive).OrderBy(worker => worker.Name).ToList();

        private static void SetSchedules(ScheduleModel schedules) =>
            JsonFile.WriteAtomically("Schedules", schedules);

        private string GetMessage(IList<Schedule> schedules)
        {
            var text = "";
            foreach(var schedule in schedules)
            {
                text += "\n";
                text += $"✅ {schedule.Name.ToUpper()}: {schedule.CreatedDate.ToShortDateString()} de {schedule.CreatedDate.ToShortTimeString()} a {schedule.FinishDate.ToShortTimeString()} ";
            }
            return text;
        }
    }
}
