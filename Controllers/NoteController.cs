using LaLlamaDelBosque.Services;
using LaLlamaDelBosque.Models;
using LaLlamaDelBosque.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace LaLlamaDelBosque.Controllers
{
    [Authorize, CashCreditTransaction]
    public class NoteController: Controller
    {
        private CashRegisterModel _cashRegister = null!;
        private List<Note> Notes => _cashRegister.Notes!;
        private readonly TimeProvider _timeProvider;

        public NoteController(TimeProvider timeProvider)
        {
            _timeProvider = timeProvider;
        }

        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            _cashRegister = JsonFile.ReadOrDefault("CashRegister", new CashRegisterModel());
            _cashRegister.Notes ??= JsonFile.ReadOrDefault("Notes", new NoteModel()).Notes;
            foreach(var note in Notes.Where(note => note.ShiftDate == default))
                note.ShiftDate = _timeProvider.GetLocalNow().Date;

            if(_cashRegister.DataVersion < 1)
            {
                foreach(var day in _cashRegister.CashClosings.GroupBy(close => close.ShiftDate.Date))
                {
                    if(day.Count() != 1)
                        continue;
                    foreach(var note in PaymentsFor(day.Key, null))
                        note.CashCloseId = day.Single().Id;
                }
            }

            await next();
        }

        public IActionResult Index(string? searchText, DateTime? shiftDate, NotePaymentMethod? paymentMethod, int? closeId, int? scheduleId)
        {
            var selectedDate = shiftDate?.Date ?? _timeProvider.GetLocalNow().Date;
            if(!ModelState.IsValid)
                return BadRequest("La fecha, el cierre o el filtro no es válido.");

            var selectedClose = FindClose(selectedDate, closeId);
            if(closeId.HasValue && selectedClose is null)
                return NotFound();

            if(scheduleId.HasValue && (closeId.HasValue || !TryPendingShift(selectedDate, scheduleId.Value, out _, out _)))
                return NotFound("No hay una salida pendiente para ese turno.");
            ViewBag.ScheduleId = scheduleId;
            ViewData["SearchText"] = searchText;
            ViewData["PaymentMethod"] = paymentMethod;
            return ShowCash(selectedDate, selectedClose, PaymentsFor(selectedDate, closeId)
                .OrderBy(note => note.PaymentMethod).ThenBy(note => note.Id).ToList());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SavePayments(IFormCollection collection)
        {
            if(!TryGetContext(collection, out var date, out var closeId))
                return BadRequest("La fecha o el cierre no es válido.");
            if(closeId.HasValue)
                return BadRequest("Para editar movimientos de un cierre, use Actualizar cierre.");
            if(collection["revision"] != Revision(date, null))
                return StaleCash();

            ViewBag.ScheduleId = int.TryParse(collection["scheduleId"], out var scheduleId) ? scheduleId : (int?)null;
            var saved = PaymentsFor(date, null);
            var submitted = ReadPayments(collection, date, null, saved, out var valid);
            var draft = new CashRegisterClose { ShiftDate = date, ClosedBy = collection["closedBy"].ToString() };
            ReadCashAmounts(collection, draft, CashCreditStore.ReadCredits(_cashRegister));
            if(!valid)
                return ShowCash(date, null, submitted, "Revise las referencias y los montos de los movimientos. Use importes mayores que cero con hasta dos decimales.", draft, collection);

            ReplacePayments(saved, submitted);
            SaveCash();
            TempData["SuccessMessage"] = "Movimientos guardados. Los datos de arqueo se guardan al cerrar la caja.";
            return ShowCash(date, null, submitted, draft: draft, submittedForm: collection);
        }

        [HttpGet]
        public IActionResult Sinpe(int id)
        {
            var note = Notes.FirstOrDefault(item => item.Id == id && item.PaymentMethod == NotePaymentMethod.SINPE);
            if(note is null)
                return NotFound();
            return RedirectToAction(nameof(Index), "Note", new { shiftDate = DayKey(note.ShiftDate), closeId = note.CashCloseId }, $"sinpe-{note.Id}");
        }

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult SaveSinpe(DateTime shiftDate, string revision, int? id, string? customer,
            string? reference, string? amount, bool verified, int? creditClientId)
        {
            if(!ModelState.IsValid || shiftDate == default || !TryMoney(amount, out var value) || value <= 0)
                return BadRequest("Ingrese un monto válido mayor que cero.");
            var date = shiftDate.Date;
            if(revision != Revision(date, null))
                return StaleCash();
            customer = customer?.Trim() ?? "";
            reference = reference?.Trim() ?? "";
            if(customer.Length == 0 && reference.Length == 0)
                return BadRequest("Indique el cliente o la referencia del SINPE.");

            var note = id.HasValue ? PaymentsFor(date, null).FirstOrDefault(item => item.Id == id && item.PaymentMethod == NotePaymentMethod.SINPE) : null;
            if(id.HasValue && note is null)
                return NotFound();
            if(note?.CreditClientId.HasValue == true)
                return Conflict("Este SINPE ya tiene un abono en Créditos.");

            var credits = CashCreditStore.ReadCredits(_cashRegister);
            var account = creditClientId.HasValue ? credits.Credits.FirstOrDefault(item => item.Client.Id == creditClientId) : null;
            if(creditClientId.HasValue && (account is null || value > account.CreditSummary.Total || !verified))
                return BadRequest("Para abonar el SINPE, compruebe el pago y use un monto que no supere el saldo pendiente.");

            if(note is null)
            {
                note = new Note { Id = Notes.Select(item => item.Id).DefaultIfEmpty().Max() + 1,
                    ShiftDate = date, PaymentMethod = NotePaymentMethod.SINPE };
                Notes.Add(note);
            }

            note.CustomerName = account?.Client.Name ?? customer;
            note.Title = reference;
            note.Value = value;
            note.IsVerified = verified;
            note.CreditClientId = account?.Client.Id;
            if(account is not null)
            {
                account.CreditLines.Add(new CreditLine
                {
                    Id = account.CreditLines.Select(line => line.Id).DefaultIfEmpty().Max() + 1,
                    CreatedDate = _timeProvider.GetLocalNow().DateTime, Amount = -value,
                    Description = string.IsNullOrWhiteSpace(reference) ? "Abono SINPE de Caja" : $"Abono SINPE de Caja · {reference}",
                    CashNoteId = note.Id
                });
                account.CreditSummary.Total = Math.Round(account.CreditSummary.Total - value, 2);
                account.CreditSummary.CalculateStatus(account.Client.Limit);
                _cashRegister.Credits = credits;
            }
            SaveCash();
            return Json(new { id = note.Id, revision = Revision(date, null), note.CustomerName,
                credited = account is not null, accountBalance = account?.CreditSummary.Total });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult SaveProvider(DateTime shiftDate, string revision, IFormCollection form)
        {
            if(!ModelState.IsValid || shiftDate == default)
                return BadRequest("Seleccione una fecha válida.");
            var date = shiftDate.Date;
            if(revision != Revision(date, null))
                return StaleCash();
            var rows = ReadProviders(form, out var valid);
            if(!valid || rows.Count != 1)
                return BadRequest("Indique el proveedor y un monto por fondo. Agregue una referencia si usó un fondo externo.");

            var provider = rows[0];
            var saved = ProvidersFor(date);
            if(provider.Id.HasValue)
            {
                var previous = saved.FirstOrDefault(item => item.Id == provider.Id);
                if(previous is null)
                    return NotFound();
                saved.Remove(previous);
            }
            provider.Id ??= Guid.NewGuid();
            saved.Add(provider);
            _cashRegister.PendingProviders[DayKey(date)] = saved;
            SaveCash();
            return Json(new { id = provider.Id, revision = Revision(date, null) });
        }

        [HttpGet]
        public IActionResult Create()
        {
            return View(new Note { ShiftDate = _timeProvider.GetLocalNow().Date });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create(Note model)
        {
            if(!ModelState.IsValid)
                return View(model);

            model.CashCloseId = null;
            model.CreditClientId = null;
            model.Id = Notes.Any() ? Notes.Max(n => n.Id) + 1 : 1;
            Notes.Add(model);
            SaveCash();
            TempData["SuccessMessage"] = "Nota creada correctamente.";
            return RedirectToAction(nameof(Index), new { shiftDate = model.ShiftDate.ToString("yyyy-MM-dd") });
        }

        [HttpGet]
        public IActionResult Edit(int id)
        {
            var note = Notes.FirstOrDefault(n => n.Id == id);
            if(note is null)
                return NotFound();

            if(note.CashCloseId.HasValue)
                return RedirectToAction(nameof(Index), new { shiftDate = note.ShiftDate.ToString("yyyy-MM-dd"), closeId = note.CashCloseId });
            return View(note);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Edit(Note model)
        {
            if(!ModelState.IsValid)
                return View(model);

            var note = Notes.FirstOrDefault(n => n.Id == model.Id);
            if(note is null)
                return NotFound();

            if(note.CashCloseId.HasValue || note.CreditClientId.HasValue)
                return Conflict("Edite los movimientos desde su cierre de caja.");

            note.Title = model.Title;
            note.Value = model.Value;
            note.PaymentMethod = model.PaymentMethod;
            note.ShiftDate = model.ShiftDate.Date;
            note.IsVerified = model.IsVerified;
            SaveCash();
            TempData["SuccessMessage"] = "Nota actualizada correctamente.";
            return RedirectToAction(nameof(Index), new { shiftDate = model.ShiftDate.ToString("yyyy-MM-dd") });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Delete(int id)
        {
            if(Notes.Any(note => note.Id == id && (note.CashCloseId.HasValue || note.CreditClientId.HasValue)))
                return Conflict("Edite los movimientos desde su cierre de caja.");
            var removed = Notes.RemoveAll(n => n.Id == id) > 0;
            if(!removed)
                return NotFound();

            SaveCash();
            TempData["SuccessMessage"] = "Nota eliminada correctamente.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ToggleVerified(int id, DateTime shiftDate)
        {
            var note = Notes.FirstOrDefault(n => n.Id == id);
            if(note is null)
                return NotFound();

            if(note.CashCloseId.HasValue || note.CreditClientId.HasValue)
                return Conflict("Edite los movimientos desde su cierre de caja.");

            note.IsVerified = !note.IsVerified;
            SaveCash();
            return RedirectToAction(nameof(Index), new { shiftDate = shiftDate.ToString("yyyy-MM-dd") });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SaveCashClose(IFormCollection collection)
        {
            if(!TryGetContext(collection, out var date, out var closeId))
                return BadRequest("La fecha o el cierre no es válido.");

            var existing = FindClose(date, closeId);
            if(closeId.HasValue && existing is null)
                return NotFound();
            if(collection["revision"] != Revision(date, closeId))
                return StaleCash();

            var scheduleId = int.TryParse(collection["scheduleId"], out var shiftId) ? shiftId : (int?)null;
            Schedule? pendingSchedule = null;
            if(scheduleId.HasValue && (existing is not null || !TryPendingShift(date, scheduleId.Value, out pendingSchedule, out _)))
                return Conflict("El turno seleccionado ya no tiene una salida pendiente.");
            ViewBag.ScheduleId = scheduleId;
            var saved = PaymentsFor(date, closeId);
            var submitted = ReadPayments(collection, date, closeId, saved, out var paymentsValid);
            var responsible = collection["closedBy"].ToString();
            var workers = WorkerCatalog.Read().Workers;
            var assigned = pendingSchedule is null ? null : ShiftStore.WorkerId(pendingSchedule, workers);
            var historicName = existing?.ClosedBy ?? (assigned is null ? pendingSchedule?.Name : null);
            var keepResponsible = responsible == "historical" && !string.IsNullOrWhiteSpace(historicName);
            var worker = int.TryParse(responsible, out var workerId)
                ? workers.FirstOrDefault(item => item.Id == workerId && (item.IsActive || item.Id == assigned))
                : null;

            var cashClose = new CashRegisterClose
            {
                Id = existing?.Id ?? (_cashRegister.CashClosings.Count == 0 ? 1 : _cashRegister.CashClosings.Max(close => close.Id) + 1),
                ShiftDate = date,
                ScheduleId = existing?.ScheduleId,
                ActualExit = existing?.ActualExit,
                BankDeposit = existing?.BankDeposit ?? 0,
                ClosedAt = existing?.ClosedAt ?? _timeProvider.GetLocalNow().DateTime,
                WorkerId = keepResponsible ? existing?.WorkerId : worker?.Id,
                ClosedBy = keepResponsible ? historicName! : worker is not null && existing?.WorkerId == worker.Id
                    ? existing!.ClosedBy : worker?.Name ?? ""
            };

            var shiftError = LinkClosingShift(cashClose, scheduleId, worker);
            var credits = CashCreditStore.ReadCredits(_cashRegister);
            var amountsValid = ReadCashAmounts(collection, cashClose, credits, existing);
            var validAwards = ValidatePrizeLinks(cashClose, existing);
            var previousOffsets = GetOffsets(existing?.Prizes);
            var offsets = GetOffsets(cashClose.Prizes);
            var offsetsValid = offsets.All(offset => credits.Credits.Any(credit => credit.Client.Id == offset.Key &&
                (offset.Value <= previousOffsets.GetValueOrDefault(offset.Key)
                    || offset.Value <= Math.Round(credit.CreditSummary.Total + previousOffsets.GetValueOrDefault(offset.Key), 2))));
            var error = !paymentsValid ? "Revise las referencias y los montos de los movimientos."
                : !keepResponsible && worker is null ? "Seleccione a la persona responsable del cierre."
                : shiftError is not null ? shiftError
                : !amountsValid ? "Revise el efectivo contado, los gastos de proveedores y los premios. Si identifica a un cliente, selecciónelo de la lista."
                : !validAwards ? "Seleccione un resultado de Premios para cada pago nuevo. Revise que corresponda al día del cierre o a una fecha anterior."
                : !PrizeTotalsAreValid(cashClose, existing) ? "El efectivo más el rebajo supera el saldo disponible del premio seleccionado."
                : !offsetsValid ? "El rebajo supera el saldo pendiente de una cuenta. Revise los premios y su saldo actualizado."
                : submitted.Any(note => !note.IsVerified) ? "Compruebe todos los pagos SINPE y Tarjeta antes de cerrar."
                : !cashClose.IsBalanced ? $"El cierre no cuadra. Diferencia de caja: {cashClose.Difference.ToCRC()}. Diferencia de proveedores: {cashClose.ProviderDifference.ToCRC()}. Efectivo por distribuir: {cashClose.AllocationDifference.ToCRC()}."
                : null;

            if(error is not null)
                return ShowCash(date, existing, submitted, error, cashClose, collection);

            ApplyPrizeOffsets(credits, cashClose, previousOffsets);
            cashClose.AccountsReceivable = existing is null
                ? Outstanding(credits)
                : Math.Max(0, Math.Round(existing.AccountsReceivable + previousOffsets.Values.Sum() - offsets.Values.Sum(), 2));

            foreach(var note in submitted)
                note.CashCloseId = cashClose.Id;
            ReplacePayments(saved, submitted);
            if(existing is not null)
                _cashRegister.CashClosings.Remove(existing);
            _cashRegister.CashClosings.Add(cashClose);
            if(existing is null)
                _cashRegister.PendingProviders.Remove(DayKey(date));
            if(cashClose.ScheduleId.HasValue)
                _cashRegister.PendingShiftExits.Remove(cashClose.ScheduleId.Value);
            if(scheduleId.HasValue)
                _cashRegister.PendingShiftExits.Remove(scheduleId.Value);
            SaveCash();

            TempData["SuccessMessage"] = "Cierre de caja guardado con sus movimientos.";
            return RedirectToAction(nameof(Index), new { shiftDate = date.ToString("yyyy-MM-dd"), closeId = cashClose.Id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteCashClose(int closeId, string revision)
        {
            var cashClose = _cashRegister.CashClosings.FirstOrDefault(close => close.Id == closeId);
            if(cashClose is null)
                return NotFound();

            if(revision != Revision(cashClose.ShiftDate.Date, closeId))
                return StaleCash();

            if(cashClose.ScheduleId.HasValue)
                return Conflict("El cierre está vinculado a un turno finalizado.");

            foreach(var payment in Notes.Where(note => note.CashCloseId == closeId))
                payment.CashCloseId = null;

            if(GetOffsets(cashClose.Prizes).Count > 0)
                return Conflict("Este cierre tiene rebajos de deuda. Retire los rebajos desde el cierre antes de eliminarlo.");

            _cashRegister.CashClosings.Remove(cashClose);
            SaveCash();
            TempData["SuccessMessage"] = "Cierre eliminado. Sus movimientos quedaron disponibles para un nuevo cierre.";
            return RedirectToAction(nameof(Index), new { shiftDate = cashClose.ShiftDate.ToString("yyyy-MM-dd") });
        }

        public IActionResult Search(SearchModel srcModel)
        {
            return RedirectToAction(nameof(Index), new { searchText = srcModel.SearchText });
        }

        private IActionResult ShowCash(DateTime date, CashRegisterClose? existing, List<Note> payments,
            string? error = null, CashRegisterClose? draft = null, IFormCollection? submittedForm = null)
        {
            var closeId = existing?.Id;
            ViewBag.ShiftDate = date.ToString("yyyy-MM-dd");
            var credits = CashCreditStore.ReadCredits(_cashRegister);
            var applied = GetOffsets(existing?.Prizes);
            var visibleClose = draft ?? existing ?? new CashRegisterClose { ShiftDate = date, Providers = ProvidersFor(date) };
            var allWorkers = WorkerCatalog.Read().Workers;
            if(ViewBag.ScheduleId is int scheduleId && TryPendingShift(date, scheduleId, out var schedule, out var exit))
            {
                ViewBag.PendingWorkerId = ShiftStore.WorkerId(schedule!, allWorkers);
                ViewBag.PendingWorkerName = schedule!.Name;
                ViewBag.PendingExit = exit;
                ViewBag.ShiftWorkers = DaySchedules(date).Where(item => !item.IsCompleted
                    && !_cashRegister.CashClosings.Any(close => close.ScheduleId == item.Id))
                    .Select(item => ShiftStore.WorkerId(item, allWorkers)).ToHashSet();
            }
            visibleClose.AccountsReceivable = existing?.AccountsReceivable ?? Outstanding(credits);
            ViewBag.CashClose = visibleClose;
            ViewBag.HistoricalPrizes = HistoricalPrizes(existing);
            ViewBag.CreditAccounts = credits.Credits.Select(credit => new PrizeCreditOption(credit.Client.Id, credit.Client.Name,
                    Math.Round(Math.Max(0, credit.CreditSummary.Total), 2),
                    Math.Round(Math.Max(0, credit.CreditSummary.Total) + applied.GetValueOrDefault(credit.Client.Id), 2)))
                .OrderBy(account => account.Name).ToList();
            ViewBag.DailyClosings = _cashRegister.CashClosings.Where(close => close.ShiftDate.Date == date)
                .OrderBy(close => close.ClosedAt == default ? close.ShiftDate : close.ClosedAt).ToList();
            ViewBag.SelectedCloseId = closeId;
            var shiftWorkers = ViewBag.ShiftWorkers as HashSet<int?>;
            ViewBag.Collaborators = allWorkers.Where(worker => (worker.IsActive && (shiftWorkers is null || shiftWorkers.Contains(worker.Id)))
                    || (ViewBag.PendingWorkerId is int assigned && assigned == worker.Id))
                .OrderBy(worker => worker.Name).ToList();
            ViewBag.RecordedResponsible = existing?.ClosedBy ??
                (ViewBag.PendingWorkerId is null ? ViewBag.PendingWorkerName as string : null);
            ViewBag.AwardOptions = PrizeOptions(date).ToList();
            ViewBag.OtherPrizePayments = _cashRegister.CashClosings.Where(close => close.Id != closeId)
                .SelectMany(close => close.Prizes ?? []).Where(prize => prize.AwardKey is not null)
                .GroupBy(prize => prize.AwardKey!).ToDictionary(group => group.Key, group => group.Sum(prize => prize.CashPaid + prize.DebtOffset));
            ViewBag.Revision = Revision(date, closeId);
            ViewBag.SubmittedForm = submittedForm;
            ViewBag.Error = error;
            // Preserve the submitted registration order, including any incomplete rows.
            return View(nameof(Index), payments);
        }

        private static string DayKey(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private List<ProviderExpense> ProvidersFor(DateTime date) =>
            _cashRegister.PendingProviders.GetValueOrDefault(DayKey(date)) ?? [];

        private static IEnumerable<Schedule> DaySchedules(DateTime date) =>
            ShiftStore.Read().Schedules.Where(schedule => schedule.CreatedDate.Date == date);

        private bool TryPendingShift(DateTime date, int id, out Schedule? schedule, out DateTime exit)
        {
            schedule = DaySchedules(date).FirstOrDefault(item => item.Id == id && !item.IsCompleted);
            return _cashRegister.PendingShiftExits.TryGetValue(id, out exit) && schedule is not null
                && !_cashRegister.CashClosings.Any(close => close.ScheduleId == id);
        }

        private string? LinkClosingShift(CashRegisterClose close, int? scheduleId, Worker? worker)
        {
            var currentId = scheduleId ?? close.ScheduleId;
            if(!currentId.HasValue)
                return null;
            var day = DaySchedules(close.ShiftDate).ToList();
            var initial = day.FirstOrDefault(schedule => schedule.Id == currentId);
            if(initial is null)
                return "No se encontró el turno de este cierre.";

            var workers = WorkerCatalog.Read().Workers;
            var exit = close.ActualExit ?? _cashRegister.PendingShiftExits.GetValueOrDefault(currentId.Value);
            var target = initial;
            if(worker is not null && ShiftStore.WorkerId(initial, workers) != worker.Id)
            {
                var options = day.Where(schedule => !schedule.IsCompleted
                    && ShiftStore.WorkerId(schedule, workers) == worker.Id
                    && !_cashRegister.CashClosings.Any(saved => saved.ScheduleId == schedule.Id && saved.Id != close.Id))
                    .Where(schedule => ShiftStore.TryExit(schedule,
                        TimeOnly.FromDateTime(_cashRegister.PendingShiftExits.GetValueOrDefault(schedule.Id, exit)),
                        _timeProvider.GetLocalNow().DateTime, out _)).ToList();
                if(options.Count != 1)
                    return "La persona seleccionada debe tener un único turno compatible con la hora de salida. Abra su turno desde el calendario si el horario es distinto.";
                target = options[0];
                exit = _cashRegister.PendingShiftExits.GetValueOrDefault(target.Id, exit);
            }
            if(!ShiftStore.TryExit(target, TimeOnly.FromDateTime(exit), _timeProvider.GetLocalNow().DateTime, out var actual))
                return "La salida no corresponde al horario seleccionado.";

            close.ScheduleId = target.Id;
            close.ActualExit = actual;
            return null;
        }

        private List<Note> PaymentsFor(DateTime date, int? closeId) =>
            Notes.Where(note => note.ShiftDate.Date == date && note.CashCloseId == closeId).ToList();

        private CashRegisterClose? FindClose(DateTime date, int? closeId) =>
            _cashRegister.CashClosings.FirstOrDefault(close => close.Id == closeId && close.ShiftDate.Date == date);

        private string Revision(DateTime date, int? closeId) =>
            Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                Payments = PaymentsFor(date, closeId),
                Providers = closeId.HasValue ? null : ProvidersFor(date),
                Close = FindClose(date, closeId),
                AvailableAwards = PrizeOptions(date),
                DailyCloseIds = _cashRegister.CashClosings.Where(close => close.ShiftDate.Date == date)
                    .Select(close => close.Id).OrderBy(id => id)
            })));

        private IActionResult StaleCash() =>
            Conflict("La caja cambió desde que abrió esta página. Vuelva a abrir el día antes de guardar para conservar los movimientos registrados.");

        private static bool TryGetContext(IFormCollection form, out DateTime date, out int? closeId)
        {
            closeId = null;
            if(!DateTime.TryParseExact(form["shiftDate"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                return false;
            if(string.IsNullOrEmpty(form["closeId"]))
                return true;
            if(!int.TryParse(form["closeId"], out var id) || id <= 0)
                return false;
            closeId = id;
            return true;
        }

        private static List<Note> ReadPayments(IFormCollection form, DateTime date, int? closeId,
            List<Note> saved, out bool valid)
        {
            var payments = new List<Note>();
            var usedIds = new HashSet<int>();
            var savedIds = saved.Where(note => note.PaymentMethod == NotePaymentMethod.SINPE).Select(note => note.Id).ToHashSet();
            valid = form["paymentRows"] == "present";

            var ids = form["sinpeIds"];
            var titles = form["sinpeTitles"];
            var amounts = form["sinpeAmounts"];
            var customers = form["sinpeCustomers"];
            var verified = form["sinpeVerified"].ToHashSet();
            valid &= ids.Count == titles.Count && ids.Count == amounts.Count && ids.Count == customers.Count;
            for(var i = 0; i < ids.Count; i++)
            {
                var key = ids[i];
                var title = i < titles.Count ? titles[i]?.Trim() ?? "" : "";
                var hasAmount = TryMoney(i < amounts.Count ? amounts[i] : null, out var amount);
                if(!int.TryParse(key, out var id))
                {
                    valid &= key?.StartsWith("new-", StringComparison.Ordinal) == true;
                    id = 0;
                }
                else if(id <= 0 || !savedIds.Contains(id) || !usedIds.Add(id))
                {
                    valid = false;
                    id = 0;
                }

                var previous = saved.FirstOrDefault(note => note.Id == id);
                var customer = i < customers.Count ? customers[i]?.Trim() ?? "" : "";
                valid &= (title.Length > 0 || customer.Length > 0) && hasAmount && (amount > 0 || previous?.Value == amount);
                if(previous?.CreditClientId.HasValue == true)
                    valid &= previous.Value == amount && previous.CustomerName == customer && previous.Title == title;
                payments.Add(new Note
                {
                    Id = id, Title = title, CustomerName = customer, CreditClientId = previous?.CreditClientId,
                    Value = amount, PaymentMethod = NotePaymentMethod.SINPE,
                    ShiftDate = date, CashCloseId = closeId, IsVerified = verified.Contains(key)
                });
            }

            valid &= saved.Where(note => note.CreditClientId.HasValue).All(note => usedIds.Contains(note.Id));

            var cards = saved.Where(note => note.PaymentMethod == NotePaymentMethod.Tarjeta).ToList();
            var hasCardAmount = TryMoney(form["cardTotal"], out var cardAmount);
            var cardVerified = form["cardVerified"] == "yes";
            valid &= hasCardAmount;
            if(hasCardAmount && cardAmount == Math.Round(cards.Sum(note => note.Value), 2))
            {
                if(cards.All(note => note.IsVerified) == cardVerified)
                    payments.AddRange(cards.Select(note => new Note
                    {
                        Id = note.Id, Title = note.Title, Value = note.Value, PaymentMethod = note.PaymentMethod,
                        ShiftDate = date, CashCloseId = closeId, IsVerified = note.IsVerified
                    }));
                else if(cardVerified)
                    payments.AddRange(cards.Select(note => new Note
                    {
                        Id = note.Id, Title = note.Title, Value = note.Value, PaymentMethod = note.PaymentMethod,
                        ShiftDate = date, CashCloseId = closeId, IsVerified = true
                    }));
                else if(cardAmount > 0)
                    payments.Add(CardPayment(cards[0].Id, date, closeId, cardAmount, false));
            }
            else if(cardAmount > 0)
                payments.Add(CardPayment(cards.FirstOrDefault()?.Id ?? 0, date, closeId, cardAmount, cardVerified));

            return payments;
        }

        private static Note CardPayment(int id, DateTime date, int? closeId, double amount, bool verified) =>
            new() { Id = id, ShiftDate = date, CashCloseId = closeId, Title = "Total de tarjeta",
                Value = amount, PaymentMethod = NotePaymentMethod.Tarjeta, IsVerified = verified };

        private void ReplacePayments(List<Note> saved, List<Note> submitted)
        {
            var nextId = Notes.Count == 0 ? 1 : Notes.Max(note => note.Id) + 1;
            foreach(var note in submitted.Where(note => note.Id == 0))
                note.Id = nextId++;

            foreach(var note in saved)
                Notes.Remove(note);
            Notes.AddRange(submitted);
        }

        private static bool ReadCashAmounts(IFormCollection form, CashRegisterClose close, CreditModel credits, CashRegisterClose? existing = null)
        {
            var valid = true;
            double Amount(string key)
            {
                var raw = form[key].ToString();
                if(string.IsNullOrWhiteSpace(raw))
                    return 0;
                valid &= TryMoney(raw, out var amount);
                return amount;
            }

            close.InitialCash = Amount("initialCash");
            close.CashReceived = Amount("cashReceived");
            close.FinalCash = Amount("finalCash");
            close.CountedCash = Amount("countedCash");
            valid &= !string.IsNullOrWhiteSpace(form["countedCash"]);
            close.CashRemoved = Amount("cashRemoved");
            valid &= ReadPrizes(form, close, credits, HistoricalPrizes(existing));
            close.ProviderInitialCash = Amount("providerInitialCash");
            close.ProviderFinalCash = Amount("providerFinalCash");

            close.Providers = ReadProviders(form, out var providersValid);
            return valid && providersValid;
        }

        private static List<ProviderExpense> ReadProviders(IFormCollection form, out bool valid)
        {
            var names = form["providerNames"];
            var funds = form["providerFund"];
            var external = form["providerExternal"];
            var cash = form["providerCash"];
            var references = form["providerReferences"];
            var ids = form["providerIds"];
            valid = names.Count == funds.Count && names.Count == external.Count && names.Count == cash.Count
                && names.Count == references.Count && names.Count == ids.Count;
            var result = new List<ProviderExpense>();
            for(var i = 0; i < names.Count; i++)
            {
                var name = names[i]?.Trim() ?? "";
                var reference = i < references.Count ? references[i]?.Trim() ?? "" : "";
                var amounts = ReadSplit(funds, external, cash, i);
                valid &= name.Length > 0 && amounts.Valid && amounts.Total > 0 && (amounts.External == 0 || reference.Length > 0);
                result.Add(new ProviderExpense
                {
                    Id = i < ids.Count && Guid.TryParse(ids[i], out var id) ? id : null,
                    Name = name, Amount = amounts.Total, ProviderFundAmount = amounts.Fund,
                    ExternalAmount = amounts.External, MainCashAmount = amounts.Cash, Reference = reference
                });
            }
            return result;
        }

        private static (double Fund, double External, double Cash, double Total, bool Valid) ReadSplit(
            Microsoft.Extensions.Primitives.StringValues fund, Microsoft.Extensions.Primitives.StringValues external,
            Microsoft.Extensions.Primitives.StringValues cash, int index)
        {
            static bool AmountAt(Microsoft.Extensions.Primitives.StringValues values, int index, out double amount)
            {
                amount = 0;
                return index < values.Count && (string.IsNullOrWhiteSpace(values[index]) || TryMoney(values[index], out amount));
            }

            var validFund = AmountAt(fund, index, out var fromFund);
            var validExternal = AmountAt(external, index, out var fromExternal);
            var validCash = AmountAt(cash, index, out var fromCash);
            return (fromFund, fromExternal, fromCash, Math.Round(fromFund + fromExternal + fromCash, 2),
                validFund && validExternal && validCash);
        }

        private static bool ReadPrizes(IFormCollection form, CashRegisterClose close, CreditModel credits, List<CashPrize> historical)
        {
            var paid = form["prizeCash"];
            var funds = form["prizeFund"];
            var external = form["prizeExternal"];
            var references = form["prizeReferences"];
            var offsets = form["prizeOffsets"];
            var clients = form["prizeClients"];
            var awards = form["prizeAwards"];
            var valid = paid.Count == offsets.Count && paid.Count == clients.Count && paid.Count == awards.Count && paid.Count == funds.Count && paid.Count == external.Count && paid.Count == references.Count;
            close.Prizes = new List<CashPrize>();
            for(var i = 0; i < paid.Count; i++)
            {
                var amounts = ReadSplit(funds, external, paid, i);
                var reference = i < references.Count ? references[i]?.Trim() ?? "" : "";
                var rawOffset = i < offsets.Count ? offsets[i] : null;
                double offset = 0;
                var offsetValid = string.IsNullOrWhiteSpace(rawOffset) || TryMoney(rawOffset, out offset);
                var choice = i < clients.Count ? clients[i] ?? "" : "";
                var awardKey = i < awards.Count && !string.IsNullOrEmpty(awards[i]) ? awards[i] : null;
                var account = int.TryParse(choice, out var id)
                    ? credits.Credits.FirstOrDefault(credit => credit.Client.Id == id) : null;
                CashPrize? previous = null;
                if(choice.StartsWith("historical:", StringComparison.Ordinal)
                    && int.TryParse(choice.AsSpan("historical:".Length), out var row)
                    && row >= 0 && row < historical.Count)
                    previous = historical[row];
                else if(account is not null)
                    previous = historical.FirstOrDefault(item => item.ClientId == account.Client.Id && item.AwardKey == awardKey);

                var clientId = account?.Client.Id ?? previous?.ClientId;
                valid &= amounts.Valid && offsetValid && amounts.Total + offset > 0 && (amounts.External == 0 || reference.Length > 0)
                    && (choice.Length == 0 || account is not null || previous is not null)
                    && (offset == 0 || account is not null);
                close.Prizes.Add(new CashPrize
                {
                    AwardKey = awardKey, Name = previous?.Name ?? account?.Client.Name ?? "",
                    CashPaid = amounts.Total, ProviderFundAmount = amounts.Fund, ExternalAmount = amounts.External,
                    ExternalReference = reference, ClientId = clientId, DebtOffset = offset
                });
            }
            close.PrizePayments = Math.Round(close.Prizes.Sum(prize => prize.CashPaid), 2);
            return valid;
        }

        private static IEnumerable<CashAwardOption> PrizeOptions(DateTime date) =>
            CashAwardLinks.ReadAwards().Awards.Where(award => award.Date.Date <= date.Date)
                .OrderByDescending(award => award.Date)
                .SelectMany(award => award.AwardLines.OrderBy(line => line.Order)
                    .Select(line => new CashAwardOption(CashAwardLinks.Key(award.Id, line.Order), award.Date, line.Description, line.Number, line.Award)))
                .DistinctBy(option => option.Key);

        private static List<CashPrize> HistoricalPrizes(CashRegisterClose? existing) =>
            existing?.Prizes ?? (existing is { PrizePayments: > 0 }
                ? [new CashPrize { Name = "Total histórico", CashPaid = existing.PrizePayments }]
                : []);

        private static bool ValidatePrizeLinks(CashRegisterClose close, CashRegisterClose? existing)
        {
            var keys = PrizeOptions(close.ShiftDate).Select(option => option.Key).ToHashSet();
            // An existing unlinked payout may be kept as-is or associated with a result.
            var historical = HistoricalPrizes(existing).Where(prize => prize.AwardKey is null).ToList();

            foreach(var prize in close.Prizes ?? [])
            {
                if(prize.AwardKey is not null)
                {
                    if(!keys.Contains(prize.AwardKey))
                        return false;
                    continue;
                }
                var legacy = historical.FindIndex(item => item.Name == prize.Name && item.CashPaid == prize.CashPaid
                    && item.ClientId == prize.ClientId && item.DebtOffset == prize.DebtOffset);
                if(legacy < 0)
                    return false;
                historical.RemoveAt(legacy);
            }
            return true;
        }

        private bool PrizeTotalsAreValid(CashRegisterClose closing, CashRegisterClose? existing)
        {
            var limits = PrizeOptions(closing.ShiftDate).ToDictionary(option => option.Key, option => option.Total);
            var used = _cashRegister.CashClosings.Where(close => close.Id != existing?.Id)
                .SelectMany(close => close.Prizes ?? []).Where(prize => prize.AwardKey is not null)
                .GroupBy(prize => prize.AwardKey!).ToDictionary(group => group.Key, group => group.Sum(prize => prize.CashPaid + prize.DebtOffset));
            return (closing.Prizes ?? []).Where(prize => prize.AwardKey is not null).GroupBy(prize => prize.AwardKey!)
                .All(group => limits.TryGetValue(group.Key, out var limit) &&
                    Math.Round(group.Sum(prize => prize.CashPaid + prize.DebtOffset), 2)
                    <= Math.Max(Math.Round(limit - used.GetValueOrDefault(group.Key), 2),
                        Math.Round((existing?.Prizes ?? []).Where(prize => prize.AwardKey == group.Key).Sum(prize => prize.CashPaid + prize.DebtOffset), 2)));
        }

        private static Dictionary<int, double> GetOffsets(List<CashPrize>? prizes) =>
            (prizes ?? []).Where(prize => prize.ClientId.HasValue && prize.DebtOffset > 0)
                .GroupBy(prize => prize.ClientId!.Value)
                .ToDictionary(group => group.Key, group => Math.Round(group.Sum(prize => prize.DebtOffset), 2));

        private static double Outstanding(CreditModel credits) =>
            Math.Round(credits.Credits.Sum(credit => Math.Max(0, credit.CreditSummary.Total)), 2);

        private void ApplyPrizeOffsets(CreditModel credits, CashRegisterClose close, Dictionary<int, double> previous)
        {
            var offsets = GetOffsets(close.Prizes);
            if(previous.Count == 0 && offsets.Count == 0)
                return;

            foreach(var credit in credits.Credits)
            {
                var clientId = credit.Client.Id;
                var prior = previous.GetValueOrDefault(clientId);
                var amount = offsets.GetValueOrDefault(clientId);
                if(prior == amount)
                    continue;
                var line = credit.CreditLines.FirstOrDefault(item => item.CashCloseId == close.Id);
                if(amount == 0 && line is not null)
                    credit.CreditLines.Remove(line);
                else if(line is not null)
                    line.Amount = -amount;
                else
                {
                    credit.CreditLines.Add(new CreditLine
                    {
                        Id = credit.CreditLines.Count == 0 ? 1 : credit.CreditLines.Max(item => item.Id) + 1,
                        CreatedDate = close.ShiftDate,
                        Description = $"Rebajo de premio · cierre #{close.Id}",
                        Amount = -amount, CashCloseId = close.Id
                    });
                }
                credit.CreditSummary.Total = Math.Round(credit.CreditSummary.Total + prior - amount, 2);
                credit.CreditSummary.CalculateStatus(credit.Client.Limit);
            }
            _cashRegister.Credits = credits;
        }

        private static bool TryMoney(string? value, out double amount)
        {
            // Number inputs submit using a decimal point regardless of browser locale.
            var valid = decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed)
                && parsed >= 0 && parsed <= 999_999_999_999m && decimal.Round(parsed, 2) == parsed;
            amount = valid ? (double)parsed : 0;
            return valid;
        }

        private void SaveCash()
        {
            // A close and its payment assignments must commit as one file replacement.
            _cashRegister.DataVersion = 2;
            JsonFile.WriteAtomically("CashRegister", _cashRegister);
        }
    }
}
