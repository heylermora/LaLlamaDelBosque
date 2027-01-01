using LaLlamaDelBosque.Services;
using LaLlamaDelBosque.Models;
using LaLlamaDelBosque.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Globalization;
using System.Security.Cryptography;

namespace LaLlamaDelBosque.Controllers
{
    [Authorize, CashTransaction]
    public class NoteController: Controller
    {
        private CashRegisterModel _cashRegister = null!;
        private int? _scheduleId;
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

            foreach(var (shift, prizes) in _cashRegister.ShiftPrizes)
            {
                for(var index = 0; index < prizes.Count; index++)
                {
                    prizes[index].Id ??= new Guid(SHA256.HashData(
                        System.Text.Encoding.UTF8.GetBytes($"cash-prize:{shift}:{index}")).AsSpan(0, 16));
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

            if(selectedClose is not null)
            {
                ViewBag.Payments = PaymentsFor(selectedDate, closeId);
                return View("Receipt", selectedClose);
            }
            if(!OpenShift(selectedDate, scheduleId))
                return RedirectToAction("Turn", "Schedule", new { shiftDate = DayKey(selectedDate) });
            return ShowClosing(selectedDate);
        }

        [HttpGet]
        public IActionResult Movements(DateTime shiftDate, int? scheduleId, string? section)
        {
            if(!ModelState.IsValid || !OpenShift(shiftDate.Date, scheduleId, requireExit: false))
                return RedirectToAction("Turn", "Schedule", new { shiftDate = DayKey(shiftDate) });

            var date = shiftDate.Date;
            var schedule = DaySchedules(date).First(item => item.Id == scheduleId);
            ViewBag.ShiftDate = DayKey(date);
            ViewBag.PendingWorkerName = schedule.Name;
            ViewBag.PendingExit = _cashRegister.PendingShiftExits.TryGetValue(schedule.Id, out var exit) ? exit : (DateTime?)null;
            ViewBag.ActiveSection = section switch { "salidas" or "proveedores" => 1, "premios" => 2, _ => 0 };
            ViewBag.QuickEntry = section switch { "sinpe" => "sinpe", "proveedores" => "provider", "premios" => "prize", _ => "" };
            ViewBag.CashClose = RecordedMovements(date);
            return View("Movements", PaymentsFor(date, null).OrderBy(note => note.Id).ToList());
        }

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult SaveCard(DateTime shiftDate, int? scheduleId, string? cardTotal, bool verified)
        {
            var date = shiftDate.Date;
            if(!ModelState.IsValid || !OpenShift(date, scheduleId, requireExit: false))
                return Conflict("Abra los movimientos de un turno activo.");
            if(!TryMoney(cardTotal, out var total))
                return BadRequest("Ingrese un total de tarjeta válido.");

            RecordCard(date, total, verified);
            SaveCash();
            return Json(new { success = true });
        }

        private void RecordCard(DateTime date, double total, bool? verified)
        {
            var previous = PaymentsFor(date, null).Where(note => note.PaymentMethod == NotePaymentMethod.Tarjeta).ToList();
            if(total > 0 && previous.Count > 0 && total == Math.Round(previous.Sum(note => note.Value), 2))
            {
                foreach(var note in previous)
                    note.IsVerified = verified ?? note.IsVerified;
            }
            else
            {
                var recordId = previous.FirstOrDefault()?.Id ?? NextNoteId();
                foreach(var note in previous)
                    Notes.Remove(note);
                if(total > 0)
                    Notes.Add(new Note { Id = recordId, ShiftDate = date, ScheduleId = _scheduleId,
                        Title = "Total de tarjeta", PaymentMethod = NotePaymentMethod.Tarjeta, Value = total, IsVerified = verified ?? false });
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult SavePrizes(DateTime shiftDate, int? scheduleId, Guid? prizeId, IFormCollection form)
        {
            var date = shiftDate.Date;
            if(!ModelState.IsValid || !OpenShift(date, scheduleId, requireExit: false))
                return Conflict("Abra los movimientos de un turno activo.");

            var draft = new CashRegisterClose { ShiftDate = date };
            if(!ReadPrizes(form, draft) || draft.Prizes!.Count != 1)
                return BadRequest("Revise los importes, el cliente y la referencia de los fondos usados.");
            var saved = (_cashRegister.ShiftPrizes.GetValueOrDefault(_scheduleId!.Value) ?? []).ToList();
            var index = prizeId.HasValue ? saved.FindIndex(prize => prize.Id == prizeId) : -1;
            if(prizeId.HasValue && index < 0)
                return NotFound();

            var payment = draft.Prizes![0];
            payment.Id = prizeId ?? Guid.NewGuid();
            if(index >= 0)
                saved[index] = payment;
            else
                saved.Add(payment);
            draft.Prizes = saved;

            _cashRegister.ShiftPrizes[_scheduleId!.Value] = draft.Prizes!;
            SaveCash();
            return Json(new { id = payment.Id });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult DeleteMovement(DateTime shiftDate, int? scheduleId, int? sinpeId, Guid? providerId, Guid? prizeId)
        {
            var date = shiftDate.Date;
            if(!ModelState.IsValid || !OpenShift(date, scheduleId, requireExit: false))
                return Conflict("Abra los movimientos de un turno activo.");
            if(new[] { sinpeId.HasValue, providerId.HasValue, prizeId.HasValue }.Count(selected => selected) != 1)
                return BadRequest("Seleccione un movimiento.");

            if(sinpeId.HasValue)
            {
                var note = PaymentsFor(date, null).FirstOrDefault(item => item.Id == sinpeId && item.PaymentMethod == NotePaymentMethod.SINPE);
                if(note is null)
                    return NotFound();
                Notes.Remove(note);
            }
            else if(providerId.HasValue && ProvidersFor().RemoveAll(payment => payment.Id == providerId) != 1)
                return NotFound();
            else if(prizeId.HasValue && _cashRegister.ShiftPrizes.GetValueOrDefault(_scheduleId!.Value)?
                .RemoveAll(payment => payment.Id == prizeId) != 1)
                return NotFound();

            SaveCash();
            return Json(new { success = true });
        }

        [HttpGet]
        public IActionResult Sinpe(int id)
        {
            var note = Notes.FirstOrDefault(item => item.Id == id && item.PaymentMethod == NotePaymentMethod.SINPE);
            if(note is null)
                return NotFound();
            return RedirectToAction(note.CashCloseId.HasValue ? nameof(Index) : nameof(Movements), "Note", new { shiftDate = DayKey(note.ShiftDate), closeId = note.CashCloseId, scheduleId = note.ScheduleId }, $"sinpe-{note.Id}");
        }

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult SaveSinpe(DateTime shiftDate, int? scheduleId, int? id, string? customer,
            string? amount, bool verified)
        {
            if(!ModelState.IsValid || shiftDate == default || !TryMoney(amount, out var value) || value <= 0)
                return BadRequest("Ingrese un monto válido mayor que cero.");
            var date = shiftDate.Date;
            if(!OpenShift(date, scheduleId, requireExit: false))
                return Conflict("Abra los movimientos de un turno activo.");
            customer = customer?.Trim() ?? "";
            var note = id.HasValue ? PaymentsFor(date, null).FirstOrDefault(item => item.Id == id && item.PaymentMethod == NotePaymentMethod.SINPE) : null;
            if(id.HasValue && note is null)
                return NotFound();
            if(customer.Length == 0 && string.IsNullOrWhiteSpace(note?.Title))
                return BadRequest("Indique el nombre del cliente.");

            if(note is null)
            {
                note = new Note { Id = NextNoteId(),
                    ShiftDate = date, ScheduleId = _scheduleId, PaymentMethod = NotePaymentMethod.SINPE };
                Notes.Add(note);
            }

            note.CustomerName = customer;
            note.Value = value;
            note.IsVerified = verified;
            SaveCash();
            return Json(new { id = note.Id, note.CustomerName });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult SaveProvider(DateTime shiftDate, int? scheduleId, IFormCollection form)
        {
            if(!ModelState.IsValid || shiftDate == default)
                return BadRequest("Seleccione una fecha válida.");
            var date = shiftDate.Date;
            if(!OpenShift(date, scheduleId, requireExit: false))
                return Conflict("Abra los movimientos de un turno activo.");
            var rows = ReadProviders(form, out var valid);
            if(!valid || rows.Count != 1)
                return BadRequest("Indique el proveedor y un monto por fondo. Agregue una referencia si usó un fondo externo.");

            var provider = rows[0];
            var saved = ProvidersFor();
            if(provider.Id.HasValue)
            {
                var previous = saved.FirstOrDefault(item => item.Id == provider.Id);
                if(previous is null)
                    return NotFound();
                saved.Remove(previous);
            }
            provider.Id ??= Guid.NewGuid();
            saved.Add(provider);
            _cashRegister.ShiftProviders[_scheduleId!.Value] = saved;
            SaveCash();
            return Json(new { id = provider.Id });
        }

        [HttpGet]
        public IActionResult Create() => RedirectToAction("Turn", "Schedule");

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult SwitchShift(DateTime shiftDate, int? scheduleId, string? closedBy)
        {
            if(!OpenShift(shiftDate.Date, scheduleId) || !int.TryParse(closedBy, out var workerId))
                return Conflict("Seleccione un colaborador con un turno pendiente.");
            var worker = WorkerCatalog.Read().Workers.FirstOrDefault(item => item.Id == workerId && item.IsActive);
            if(worker is null)
                return NotFound();
            var draft = new CashRegisterClose { ShiftDate = shiftDate.Date };
            var error = LinkClosingShift(draft, scheduleId, worker);
            if(error is not null)
            {
                TempData["CashSwitchError"] = error;
                return RedirectToAction(nameof(Index), new { shiftDate = DayKey(shiftDate), scheduleId });
            }
            _cashRegister.PendingShiftExits[draft.ScheduleId!.Value] = draft.ActualExit!.Value;
            SaveCash();
            return RedirectToAction(nameof(Index), new { shiftDate = DayKey(shiftDate), scheduleId = draft.ScheduleId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SaveCashClose(IFormCollection collection)
        {
            if(!TryGetContext(collection, out var date, out var closeId))
                return BadRequest("La fecha o el cierre no es válido.");

            var scheduleId = FormScheduleId(collection);
            if(closeId.HasValue || !OpenShift(date, scheduleId))
                return Conflict("El cierre solo se puede guardar desde un turno pendiente.");
            TryPendingShift(date, scheduleId!.Value, out var schedule, out var exit);
            var close = RecordedMovements(date);
            close.Id = _cashRegister.CashClosings.Select(saved => saved.Id).DefaultIfEmpty().Max() + 1;
            close.ScheduleId = scheduleId;
            close.ActualExit = exit;
            close.WorkerId = ShiftStore.WorkerId(schedule!, WorkerCatalog.Read().Workers);
            close.ClosedBy = schedule!.Name;
            close.ClosedAt = _timeProvider.GetLocalNow().DateTime;
            close.DailyLotterySales = LotterySalesFor(date);

            var card = collection["cardTotal"].ToString();
            double cardTotal = 0;
            var amountsValid = ReadCountAmounts(collection, close) && (card.Length == 0 || TryMoney(card, out cardTotal));
            var error = !amountsValid ? "Revise los importes e indique cuánto efectivo contó." : null;
            if(error is not null)
                return ShowClosing(date, close, error, collection);

            if(collection.ContainsKey("cardTotal"))
                RecordCard(date, cardTotal, verified: null);
            foreach(var note in PaymentsFor(date, null))
                note.CashCloseId = close.Id;

            _cashRegister.CashClosings.Add(close);
            _cashRegister.ShiftProviders.Remove(scheduleId.Value);
            _cashRegister.ShiftPrizes.Remove(scheduleId.Value);
            _cashRegister.PendingShiftExits.Remove(scheduleId.Value);
            SaveCash();

            TempData["SuccessMessage"] = "Caja cerrada y turno finalizado.";
            return RedirectToAction(nameof(Index), new { shiftDate = DayKey(date), closeId = close.Id });
        }

        public IActionResult Search(SearchModel srcModel)
        {
            return RedirectToAction(nameof(Index), new { searchText = srcModel.SearchText });
        }

        private IActionResult ShowClosing(DateTime date, CashRegisterClose? attempted = null, string? error = null,
            IFormCollection? submitted = null)
        {
            TryPendingShift(date, _scheduleId!.Value, out var schedule, out var exit);
            var workers = WorkerCatalog.Read().Workers;
            var activeWorker = ShiftStore.WorkerId(schedule!, workers);
            var openWorkers = DaySchedules(date).Where(item => !item.IsCompleted
                && !_cashRegister.CashClosings.Any(close => close.ScheduleId == item.Id))
                .Select(item => ShiftStore.WorkerId(item, workers)).ToHashSet();
            ViewBag.Collaborators = workers.Where(worker => worker.IsActive && openWorkers.Contains(worker.Id) && worker.Id != activeWorker)
                .OrderBy(worker => worker.Name).ToList();
            ViewBag.PendingExit = exit;
            ViewBag.PendingWorkerName = schedule!.Name;
            ViewBag.Payments = PaymentsFor(date, null);
            ViewBag.Error = error;
            ViewBag.SubmittedForm = submitted;
            var model = attempted ?? RecordedMovements(date);
            model.DailyLotterySales = LotterySalesFor(date);
            return View(nameof(Index), model);
        }

        private CashRegisterClose RecordedMovements(DateTime date)
        {
            var prizes = _cashRegister.ShiftPrizes.GetValueOrDefault(_scheduleId!.Value) ?? [];
            return new CashRegisterClose { ShiftDate = date, Providers = ProvidersFor(), Prizes = prizes,
                PrizePayments = Math.Round(prizes.Sum(prize => prize.CashPaid), 2) };
        }

        private static double LotterySalesFor(DateTime date) =>
            Math.Round(JsonFile.ReadOrDefault("Papers", new PaperModel()).Papers
                .Where(paper => paper.CreationDate.Date == date)
                .Sum(paper => paper.Numbers.Sum(number => number.Amount + number.Busted)), 2);

        private int NextNoteId() => Notes.Select(item => item.Id).DefaultIfEmpty().Max() + 1;

        private static string DayKey(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private List<ProviderExpense> ProvidersFor() =>
            _scheduleId.HasValue ? _cashRegister.ShiftProviders.GetValueOrDefault(_scheduleId.Value) ?? [] : [];

        private bool OpenShift(DateTime date, int? id, bool requireExit = true)
        {
            if(!id.HasValue)
                return false;
            if(requireExit)
            {
                if(!TryPendingShift(date, id.Value, out _, out _))
                    return false;
            }
            else if(!DaySchedules(date).Any(schedule => schedule.Id == id && !schedule.IsCompleted
                         && schedule.CreatedDate <= _timeProvider.GetLocalNow().DateTime)
                || _cashRegister.CashClosings.Any(close => close.ScheduleId == id))
                return false;

            _scheduleId = id;
            ViewBag.ScheduleId = id;
            return true;
        }

        private static int? FormScheduleId(IFormCollection form) =>
            int.TryParse(form["scheduleId"], out var id) ? id : null;

        private static IEnumerable<Schedule> DaySchedules(DateTime date) =>
            ShiftStore.Read().Schedules.Where(schedule => schedule.CreatedDate.Date == date);

        private bool TryPendingShift(DateTime date, int id, out Schedule? schedule, out DateTime exit)
        {
            schedule = DaySchedules(date).FirstOrDefault(item => item.Id == id && !item.IsCompleted);
            exit = default;
            return schedule is not null && _cashRegister.PendingShiftExits.TryGetValue(id, out var recordedExit)
                && !_cashRegister.CashClosings.Any(close => close.ScheduleId == id)
                && ShiftStore.TryExit(schedule, TimeOnly.FromDateTime(recordedExit), _timeProvider.GetLocalNow().DateTime, out exit);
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
            Notes.Where(note => note.ShiftDate.Date == date && note.CashCloseId == closeId
                && (closeId.HasValue || note.ScheduleId == _scheduleId)).ToList();

        private CashRegisterClose? FindClose(DateTime date, int? closeId) =>
            _cashRegister.CashClosings.FirstOrDefault(close => close.Id == closeId && close.ShiftDate.Date == date);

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

        private static bool ReadCountAmounts(IFormCollection form, CashRegisterClose close)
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
            close.FinalCash = Amount("finalCash");
            close.AccountsReceivable = Amount("accountsReceivable");
            close.CountedCash = Amount("countedCash");
            close.CashRemoved = Math.Max(0, Math.Round(close.CountedCash.Value - close.FinalCash, 2));
            close.ProviderInitialCash = Amount("providerInitialCash");
            close.ProviderFinalCash = Amount("providerFinalCash");
            return valid && !string.IsNullOrWhiteSpace(form["countedCash"]);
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

        private static bool ReadPrizes(IFormCollection form, CashRegisterClose close)
        {
            var paid = form["prizeCash"];
            var funds = form["prizeFund"];
            var external = form["prizeExternal"];
            var references = form["prizeReferences"];
            var clients = form["prizeClients"];
            var valid = paid.Count == clients.Count && paid.Count == funds.Count && paid.Count == external.Count && paid.Count == references.Count;
            close.Prizes = new List<CashPrize>();
            for(var i = 0; i < paid.Count; i++)
            {
                var amounts = ReadSplit(funds, external, paid, i);
                var reference = i < references.Count ? references[i]?.Trim() ?? "" : "";
                var choice = i < clients.Count ? clients[i] ?? "" : "";
                valid &= amounts.Valid && amounts.Total > 0 && (amounts.External == 0 || reference.Length > 0);
                close.Prizes.Add(new CashPrize
                {
                    Name = choice.Trim(),
                    CashPaid = amounts.Total, ProviderFundAmount = amounts.Fund, ExternalAmount = amounts.External,
                    ExternalReference = reference
                });
            }
            close.PrizePayments = Math.Round(close.Prizes.Sum(prize => prize.CashPaid), 2);
            return valid;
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
