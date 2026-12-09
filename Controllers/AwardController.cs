using LaLlamaDelBosque.Services;
using LaLlamaDelBosque.Utils;
using LaLlamaDelBosque.Models;
using LaLlamaDelBosque.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rotativa.AspNetCore;
using Rotativa.AspNetCore.Options;

namespace LaLlamaDelBosque.Controllers
{
    [Authorize]

    public class AwardController: Controller
    {
        private AwardModel? _awards;
        private AwardModel Awards => _awards ??= CashAwardLinks.ReadAwards();
        private readonly IScrapingService _scrapingService;
        private readonly IJsonRepository _repository;
        private readonly TimeProvider _timeProvider;

        public AwardController(IScrapingService scrapingService, IJsonRepository repository, TimeProvider timeProvider)
        {
            _scrapingService = scrapingService;
            _repository = repository;
            _timeProvider = timeProvider;
        }

        // GET: CreditController
        public ActionResult Index(int? awardId)
        {
            var award = Awards.Awards.OrderByDescending(x => x.Date).ToList();
            ViewBag.PaidPrizes = CashAwardLinks.Payments().ToLookup(payment => payment.Prize.AwardKey!);
            ViewBag.OpenAwardId = awardId;
            var lotteries = GetLotteries();
            ViewBag.AvailableAwardLotteries = award.ToDictionary(x => x.Id, x => GetAvailableAwardLotteries(x, lotteries));
            ViewBag.ScrapingSources = _repository.Read<ScrapingConfiguration>("ScrapingLotteries").Processes
                .Where(x => x.Enabled)
                .ToDictionary(
                    x => x.Type,
                    x => x.Sources.Where(source => source.ShowToUser).ToList(),
                    StringComparer.OrdinalIgnoreCase);
            return View(award);
        }

        public ActionResult DetailsPdf(int Id)
        {
            return new ViewAsPdf("_Report", Awards.Awards.FirstOrDefault(a => a.Id == Id))
            {
                PageSize = Size.A4,
                FileName = $"Resumen del {_timeProvider.GetLocalNow().Date.ToShortDateString()}.pdf",
                PageMargins = new Margins(10, 20, 10, 20)
            };
        }

        // GET: AwardController/Create
        public async Task<ActionResult> Create()
        {
			try
			{
                var scraped = await _scrapingService.Add();
                Award award;
                var gate = CashCreditTransactionAttribute.Gate;
                await gate.WaitAsync(HttpContext.RequestAborted);
                try
                {
                    var existing = Awards.Awards.FirstOrDefault(item => item.Date.Date == scraped.Date.Date);
                    if(existing is null)
                    {
                        award = scraped;
                        award.Id = Awards.Awards.Select(item => item.Id).DefaultIfEmpty(-1).Max() + 1;
                        var lines = award.AwardLines.ToList();
                        award.AwardLines.Clear();
                        foreach(var line in lines)
                            AddAwardLine(award, line);
                        Awards.Awards.Add(award);
                    }
                    else
                    {
                        award = existing;
                        var linked = CashAwardLinks.Payments().Select(payment => payment.Prize.AwardKey).ToHashSet();
                        var kept = award.AwardLines.Where(line => linked.Contains(CashAwardLinks.Key(award.Id, line.Order))).ToList();
                        award.AwardLines = kept;
                        foreach(var line in scraped.AwardLines)
                        {
                            if(!kept.Any(saved => saved.Description.Equals(line.Description, StringComparison.OrdinalIgnoreCase)))
                                AddAwardLine(award, line);
                        }
                    }
                    SetAwards(Awards);
                }
                finally
                {
                    gate.Release();
                }
				if(_scrapingService.Warnings.Count > 0)
				{
					TempData["WarningMessage"] = $"Se registraron {award.AwardLines.Count} resultados. No se pudieron consultar algunas fuentes: {string.Join(" ", _scrapingService.Warnings)} Los demás resultados sí fueron procesados.";
				}
				else
				{
					TempData["SuccessMessage"] = $"Actualización completada. Se registraron {award.AwardLines.Count} resultados encontrados en las fuentes.";
				}
                return RedirectToAction(nameof(Index));
			}
			catch(Exception ex)
			{
				TempData["ErrorMessage"] = $"No se pudo completar la actualización automática: {ex.Message}. Revise las fuentes oficiales y vuelva a intentarlo.";
				return RedirectToAction(nameof(Index));
			}
		}

        // POST: AwardController/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [CashCreditTransaction]
        public ActionResult Edit(int awardId, IFormCollection collection)
        {
            try
            {
                var award = Awards.Awards.First(x => x.Id == awardId);
                var line = award.AwardLines.First(l => l.Order == int.Parse(collection["AwardLine.Order"]));

                if(CashAwardLinks.Payments().Any(payment => payment.Prize.AwardKey == CashAwardLinks.Key(awardId, line.Order)))
                    return LinkedAwardConflict();
                line.Description = collection["AwardLine.description"];
                line.Number = collection["AwardLine.number"];
                line.Busted = int.Parse(collection["AwardLine.busted"]);
                line.Amount = double.Parse(collection["AwardLine.amount"]);
                line.TimesBusted = int.Parse(collection["AwardLine.timesbusted"]);
                line.TimesAmount = double.Parse(collection["AwardLine.timesamount"]);
                line.Award = line.Amount * line.TimesAmount + line.Busted * line.TimesBusted;
                SetAwards(Awards);
                return RedirectToAction(nameof(Index));
            }
            catch(Exception ex)
            {
                return RedirectToAction("Error", "Home", new { errorMsg = ex.Message, errorStack = ex.StackTrace });
            }
        }

        // POST: AwardController/Delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [CashCreditTransaction]
        public ActionResult Delete(string id)
        {
            try
            {
                var award = Awards.Awards.First(x => x.Id == int.Parse(id));
                var keys = award.AwardLines.Select(line => CashAwardLinks.Key(award.Id, line.Order)).ToHashSet();
                if(CashAwardLinks.Payments().Any(payment => keys.Contains(payment.Prize.AwardKey!)))
                    return LinkedAwardConflict();
                Awards.Awards.Remove(award);
                SetAwards(Awards);
                return RedirectToAction(nameof(Index));
            }
            catch(Exception ex)
            {
                return RedirectToAction("Error", "Home", new { errorMsg = ex.Message, errorStack = ex.StackTrace });
            }
        }

        // POST: AwardController/Delete
        [HttpPost]
        [ValidateAntiForgeryToken]
        [CashCreditTransaction]
        public ActionResult DeleteAll()
        {
            try
            {
                if(CashAwardLinks.Payments().Any())
                    return LinkedAwardConflict();
                Awards.Awards.Clear();
                SetAwards(Awards);
                return RedirectToAction(nameof(Index));
            }
            catch(Exception ex)
            {
                return RedirectToAction("Error", "Home", new { errorMsg = ex.Message, errorStack = ex.StackTrace });
            }
        }

        // POST: AwardController/Add
        [HttpPost]
        [ValidateAntiForgeryToken]
        [CashCreditTransaction]
        public ActionResult Add(int awardId, IFormCollection collection)
        {
            try
            {
                var award = Awards.Awards.FirstOrDefault(x => x.Id == awardId);
                var selectedDescription = collection["AwardLine.Description"].FirstOrDefault() ?? collection["AwardLine.description"].FirstOrDefault() ?? string.Empty;
                var selectedLottery = GetLotteries().FirstOrDefault(x => x.Name.Equals(selectedDescription, StringComparison.OrdinalIgnoreCase));

                if(award is not null && selectedLottery is not null && !award.AwardLines.Any(x => x.Description.Equals(selectedLottery.Name, StringComparison.OrdinalIgnoreCase)) && double.Parse(collection["AwardLine.amount"]) >= 0)
                {
                    var awardLine = new AwardLine()
                    {
                        Order = selectedLottery.Order,
                        Description = selectedLottery.Name,
                        Number = collection["AwardLine.number"],
                        Amount = double.Parse(collection["AwardLine.amount"]),
                        Busted = double.Parse(collection["AwardLine.busted"]),
                        TimesBusted = double.Parse(collection["AwardLine.timesbusted"]),
                        TimesAmount = double.Parse(collection["AwardLine.timesamount"]),
                        Award = double.Parse(collection["AwardLine.amount"]) * double.Parse(collection["AwardLine.timesamount"]) + double.Parse(collection["AwardLine.busted"]) * double.Parse(collection["AwardLine.timesbusted"]),
                    };
                    AddAwardLine(award, awardLine);

                    SetAwards(Awards);
                }
                return RedirectToAction(nameof(Index));
            }
            catch(Exception ex)
            {
                return RedirectToAction("Error", "Home", new { errorMsg = ex.Message, errorStack = ex.StackTrace });
            }
        }

        private List<Lottery> GetLotteries()
        {
            var lotteries = _repository.Read<LotteryModel>("Lotteries");
            return lotteries.Lotteries;
        }

        private List<Lottery> GetAvailableAwardLotteries(Award award, List<Lottery> lotteries)
        {
            var awardDate = award.Date.Date;
            var existingDescriptions = award.AwardLines
                .Select(x => x.Description)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            return lotteries
                .Where(x => IsLotteryDrawPassed(x, awardDate) && !existingDescriptions.Contains(x.Name))
                .OrderBy(x => x.Hour)
                .ToList();
        }

        private bool IsLotteryDrawPassed(Lottery lottery, DateTime awardDate)
        {
            if(!(lottery.Days?.Contains(awardDate.DayOfWeek.ToString()) ?? true))
                return false;

            var now = _timeProvider.GetLocalNow();
            if(awardDate.Date < now.Date)
                return true;

            if(awardDate.Date > now.Date)
                return false;

            return lottery.Hour <= now.TimeOfDay;
        }

        private static void AddAwardLine(Award award, AwardLine line)
        {
            if(award.AwardLines.Any(item => item.Order == line.Order))
                line.Order = award.AwardLines.Max(item => item.Order) + 1;
            award.AwardLines.Add(line);
        }

        private ActionResult LinkedAwardConflict()
        {
            TempData["LinkedAwardError"] = "Este resultado tiene pagos en Caja. Quite el vínculo desde el cierre antes de modificarlo o eliminarlo.";
            return RedirectToAction(nameof(Index));
        }

        private static void SetAwards(AwardModel awards) => JsonFile.WriteAtomically("Awards", awards);
    }
}
