using LaLlamaDelBosque.Services;
using LaLlamaDelBosque.Models;
using LaLlamaDelBosque.Utils;
using LaLlamaDelBosque.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LaLlamaDelBosque.Controllers
{
	[Authorize, CashCreditTransaction]
	public class LotteryController: Controller
	{
		private static readonly Regex NumberTokenPattern = new(@"^\d{1,2}$", RegexOptions.Compiled);
		private static readonly Regex CompactNumberPattern = new(@"^\d{3,}$", RegexOptions.Compiled);
		private static readonly Regex NumberSplitPattern = new(@"[+,\s]+", RegexOptions.Compiled);

		private List<Lottery> _lotteries;
		private readonly List<Paper> _papers;
		private readonly List<Credit> _credits;
		private readonly List<Award> _awards;
		private readonly IJsonRepository _repository;
		private readonly TimeProvider _timeProvider;
		public LotteryController(IJsonRepository repository, TimeProvider timeProvider)
		{
			_repository = repository;
			_timeProvider = timeProvider;
			_lotteries = GetLotteries();
			_papers = GetPapers();
			_credits = GetCredits();
			_awards = GetAwards();
		}

		// GET: LotteryController
		public ActionResult Index(int? id, string lottery, DateTime? fromDate, DateTime? toDate)
		{
			try
			{
				var searchModel = new LotterySearchModel()
				{
					Id = id,
					Lottery = lottery,
					FromDate = fromDate ?? _timeProvider.GetLocalNow().DateTime,
					ToDate = toDate ?? _timeProvider.GetLocalNow().DateTime
				};

				_lotteries = _lotteries.OrderBy(l => l.Hour).ToList();
				var papers = _papers.Where(p =>
					((id != null && lottery == null && p.Id == id) ||
					(id == null && lottery != null && p.Lottery == lottery) ||
					(id != null && lottery != null && p.Id == id && p.Lottery == lottery) ||
					(lottery == "TODOS")) &&
					(p.DrawDate.Date >= searchModel.FromDate.Value.Date && p.DrawDate.Date <= searchModel.ToDate.Value.Date)
				).ToList();

				if((papers.All(p => p.DrawDate.Date == searchModel.FromDate.Value.Date &&
									searchModel.FromDate.Value.Date == searchModel.ToDate.Value.Date)
									&& !string.IsNullOrEmpty(lottery) && lottery != "TODOS" && papers.Count > 0) || papers.Count == 1)
				{
					var number = _awards.FirstOrDefault(a => a.Date.Date == searchModel.FromDate)?.AwardLines.FirstOrDefault(l => l.Description == lottery)?.Number;
					ViewBag.Number = number;
				}

				ViewData["Names"] = _lotteries;
				ViewData["LotterySearchModel"] = searchModel;

				return View(papers);
			}
			catch(Exception ex)
			{
				return RedirectToAction("Error", "Home", new { errorMsg = ex.Message, errorStack = ex.StackTrace });
			}
		}

		// GET: LotteryController/Create
		public ActionResult Create(string? dateString, string? selectedLotteries, int? clientId, bool cc = false)
		{
			// Limpiar TempData si cc es falso
			if(!cc)
				TempData.Put<Paper>("Paper", null);

			// Recuperar papelito o crear uno nuevo
			var paper = TempData.Get<Paper>("Paper") ?? new Paper { CreationDate = _timeProvider.GetLocalNow().DateTime };

			// Parsear la fecha o usar la de creación
			var date = !string.IsNullOrWhiteSpace(dateString) && DateTime.TryParse(dateString, out var parsedDate)
				? parsedDate
				: paper.CreationDate;

			// Actualizar sorteos disponibles en esa fecha
			UpdateLotteries(date);

			// Filtrar sorteos válidos desde el string recibido
			var selectedList = (selectedLotteries ?? "")
				.Split(",", StringSplitOptions.RemoveEmptyEntries)
				.Select(name => name.Trim())
				.Where(name => _lotteries.Any(l => l.Name == name))
				.Distinct()
				.ToList();

			// Actualizar el modelo con los sorteos válidos
			paper.SelectedLotteries = selectedList;

			// Actualizar datos del papelito (cliente, loterías, fecha)
			UpdatePaper(paper, string.Join(", ", selectedList), clientId, date);

            // Preparar datos para la vista
            var lotteries = (paper.Lottery ?? "")
				.Split(',', StringSplitOptions.RemoveEmptyEntries)
				.Select(x => x.Trim()).ToList();

            ViewData["Names"] = _lotteries;
			ViewData["Clients"] = _credits.Select(c => c.Client).ToList();
            ViewData["busted"] = _lotteries
                .Any(l => lotteries.Contains(l.Name, StringComparer.OrdinalIgnoreCase) && (l.Busted ?? false));

			// Guardar temporalmente el estado del papelito
			TempData.Put("Paper", paper);

			return View(paper);
		}


		// POST: LotteryController/Save
		[HttpPost]
		[ValidateAntiForgeryToken]
		public ActionResult Save(DateTime? drawDate, int? clientId, string? numbersDraftJson)
		{
			try
			{
				var paper = TempData.Get<Paper>("Paper") ?? new Paper();
                var selectedNames = Request.Form["SelectedLotteries"]
					.Select(x => x?.Trim())
					.Where(x => !string.IsNullOrWhiteSpace(x))
					.Select(x => x!)
					.Distinct()
					.ToList();

				if(selectedNames.Any())
				{
					paper.SelectedLotteries = selectedNames;
					paper.Lottery = string.Join(", ", selectedNames);
				}
				if(drawDate.HasValue) paper.DrawDate = drawDate.Value;
				if(clientId.HasValue) paper.ClientId = clientId;
				if(!string.IsNullOrWhiteSpace(numbersDraftJson))
				{
					try
					{
						var clientNumbers = JsonSerializer.Deserialize<List<Number>>(numbersDraftJson, new JsonSerializerOptions
						{
							PropertyNameCaseInsensitive = true
						});
						if(clientNumbers is not null)
						{
							paper.Numbers = clientNumbers
								.Where(n => !string.IsNullOrWhiteSpace(n.Value))
								.Select((n, i) => new Number
								{
									Id = i + 1,
									Value = n.Value?.Trim(),
									Amount = n.Amount,
									Busted = n.Busted
								}).ToList();
						}
					}
					catch { }
				}

				if(!selectedNames.Any())
				{
					TempData["ErrorMessage"] = "Debe seleccionar al menos un sorteo antes de crear el papelito.";
					TempData.Put("Paper", paper);
					return RedirectToAction(nameof(Create), new { cc = true, selectedLotteries = string.Join(",", selectedNames), dateString = drawDate?.ToString("yyyy-MM-dd"), clientId });
				}

				if(!drawDate.HasValue)
				{
					TempData["ErrorMessage"] = "La fecha de sorteo es obligatoria.";
					TempData.Put("Paper", paper);
					return RedirectToAction(nameof(Create), new { cc = true, selectedLotteries = string.Join(",", selectedNames), clientId });
				}

				UpdateLotteries(drawDate.Value);
				var availableLotteryNames = _lotteries.Select(l => l.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
				var unavailableLotteries = selectedNames
					.Where(name => !availableLotteryNames.Contains(name))
					.ToList();

				if(unavailableLotteries.Any())
				{
					TempData["ErrorMessage"] = $"Estos sorteos ya no están disponibles para la fecha seleccionada: {string.Join(", ", unavailableLotteries)}. Revise la selección antes de crear el papelito.";
					paper.SelectedLotteries = selectedNames.Except(unavailableLotteries, StringComparer.OrdinalIgnoreCase).ToList();
					paper.Lottery = string.Join(", ", paper.SelectedLotteries);
					TempData.Put("Paper", paper);
					return RedirectToAction(nameof(Create), new { cc = true, selectedLotteries = string.Join(",", paper.SelectedLotteries), dateString = drawDate?.ToString("yyyy-MM-dd"), clientId });
				}

				var validNumbers = paper.Numbers
					.Where(n => !string.IsNullOrWhiteSpace(n.Value))
					.Where(n => n.Amount > 0 || n.Busted > 0)
					.ToList();

				if(!validNumbers.Any())
				{
					TempData["ErrorMessage"] = "Debe agregar al menos una línea de números con monto válido.";
					TempData.Put("Paper", paper);
					return RedirectToAction(nameof(Create), new { cc = true, selectedLotteries = string.Join(",", selectedNames), dateString = drawDate?.ToString("yyyy-MM-dd"), clientId });
				}

				if(validNumbers.Any(n => n.Busted > n.Amount))
				{
					TempData["ErrorMessage"] = "El reventado no puede ser mayor que el monto en ninguna línea.";
					TempData.Put("Paper", paper);
					return RedirectToAction(nameof(Create), new { cc = true, selectedLotteries = string.Join(",", selectedNames), dateString = drawDate?.ToString("yyyy-MM-dd"), clientId });
				}

				paper.Numbers = validNumbers;
				var ids = new List<int>();
				if(paper != null)
				{
					var lotteryNames = (paper.SelectedLotteries?.Any() ?? false)
						? paper.SelectedLotteries.Select(x => x.Trim()).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList()
						: (paper.Lottery ?? "").Split(",", StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
					foreach(var name in lotteryNames)
					{
						var lottery = _lotteries.FirstOrDefault(l => l.Name == name);
						if(lottery == null) continue;

						var id = _papers.Any() ? _papers.Max(p => p.Id) + 1 : 1;
						ids.Add(id);
						var newPaper = new Paper
						{
							Id = id,
							Numbers = paper.Numbers.Select(n => new Number
							{
								Id = n.Id,
								Amount = n.Amount,
								Busted = n.Busted,
								Value = n.Value
							}).ToList(),
							Lottery = name,
							ClientId = paper.ClientId,
							DrawDate = new DateTime(
								paper.DrawDate.Year,
								paper.DrawDate.Month,
								paper.DrawDate.Day,
								lottery.Hour.Hours,
								lottery.Hour.Minutes,
								lottery.Hour.Seconds
							),
							CreationDate = _timeProvider.GetLocalNow().DateTime
						};

						_papers.Add(newPaper);

						if(newPaper.ClientId != null && newPaper.ClientId != -1)
						{
							var amount = newPaper.Numbers.Sum(p => p.Amount) + newPaper.Numbers.Sum(p => p.Busted);
							Add((int)newPaper.ClientId, name, amount);
						}
					}
					SetPapers(_papers);
				}
                TempData["ClearLotteryDraft"] = true;
                TempData.Put<Paper>("Paper", null);
				return RedirectToAction(nameof(Print), new { ids = string.Join(",", ids) });
			}
			catch(Exception ex)
			{
				return RedirectToAction("Error", "Home", new { errorMsg = ex.Message, errorStack = ex.StackTrace });
			}
		}

		public ActionResult Print(string? ids = null, int? id = null)
		{
			var selectedIds = new List<int>();
			if(!string.IsNullOrWhiteSpace(ids))
			{
				selectedIds = ids
					.Split(",", StringSplitOptions.RemoveEmptyEntries)
					.Select(x => int.TryParse(x.Trim(), out var parsed) ? parsed : (int?)null)
					.Where(x => x.HasValue)
					.Select(x => x!.Value)
					.Distinct()
					.ToList();
			}
			else if(id.HasValue)
			{
				selectedIds.Add(id.Value);
			}

			if(selectedIds == null || !selectedIds.Any()) return BadRequest("No se especificaron IDs válidos.");

			var papers = _papers.Where(p => selectedIds.Contains(p.Id)).ToList();
			if(!papers.Any()) return NotFound();

			var paper = papers.First();
			paper.Lottery = string.Join(", ", papers.Select(p => p.Lottery).Distinct());

			ViewData["Date"] = _timeProvider.GetLocalNow().DateTime.ToShortDateString();
			ViewData["Client"] = _credits.Select(c => c.Client).FirstOrDefault(c => c.Id == paper.ClientId)?.Name;
			ViewData["Cant"] = papers.Count;
			ViewData["Ids"] = string.Join(", ", papers.Select(p => "#" + p.Id));

			return View(paper);
		}

		// POST: LotteryController/Copy/5
		[HttpPost]
		[ValidateAntiForgeryToken]
        public ActionResult Copy(int id)
        {
            try
            {
                var sourcePaper = _papers.FirstOrDefault(p => p.Id == id);

                if (sourcePaper == null)
                {
                    TempData["ErrorMessage"] = $"No existe el papelito #{id}.";
                    return RedirectToAction(nameof(Create), new { cc = true });
                }

                var paper = TempData.Get<Paper>("Paper") ?? new Paper { CreationDate = _timeProvider.GetLocalNow().DateTime };

                paper.Numbers = sourcePaper.Numbers
                    .Select(n => new Number
                    {
                        Id = n.Id,
                        Value = n.Value,
                        Amount = n.Amount,
                        Busted = n.Busted
                    })
                    .ToList();

                TempData.Put("Paper", paper);
                TempData["ClearLotteryDraft"] = true;

                return RedirectToAction(nameof(Create), new { cc = true });
            }
            catch (Exception ex)
            {
                return RedirectToAction("Error", "Home", new { errorMsg = ex.Message, errorStack = ex.StackTrace });
            }
        }

        // POST: CreditController/Delete/5
        [HttpPost]
		[ValidateAntiForgeryToken]
		public ActionResult Delete(int id, string lottery, string fromDate, string toDate)
		{
			try
			{
				var paper = _papers.First(x => x.Id == id);
				_papers.Remove(paper);
				SetPapers(_papers);
				TempData["SuccessMessage"] = $"Papelito #{id} eliminado correctamente.";
				DateTime? parsedFromDate = DateTime.TryParse(fromDate, out var tempFromDate) ? tempFromDate : null;
				DateTime? parsedToDate = DateTime.TryParse(toDate, out var tempToDate) ? tempToDate : null;

				return RedirectToAction(nameof(Index), new { lottery, fromDate = parsedFromDate, toDate = parsedToDate });
			}
			catch(Exception ex)
			{
				return RedirectToAction("Error", "Home", new { errorMsg = ex.Message, errorStack = ex.StackTrace });
			}
		}

		#region Lottery Line
		// GET: LotteryController/Add/
		public ActionResult Add(IFormCollection collection, string? selectedLotteries)
		{
			try
			{
				double amount;
				double busted;

				var amountParsed = double.TryParse(collection["amount"], out amount);
				var bustedParsed = double.TryParse(collection["busted"], out busted);

				var numberList = ParseNumberTokens(collection["value"].ToString());
				if(!numberList.Any())
				{
					return RedirectToAction(nameof(Create), new { cc = true });
				}

				var paper = TempData.Get<Paper>("Paper") ?? new Paper();
				var selectedNames = (selectedLotteries ?? string.Empty)
					.Split(",", StringSplitOptions.RemoveEmptyEntries)
					.Select(x => x.Trim())
					.Where(x => !string.IsNullOrWhiteSpace(x))
					.Distinct()
					.ToList();
				if(selectedNames.Any())
				{
					paper.SelectedLotteries = selectedNames;
					paper.Lottery = string.Join(", ", selectedNames);
				}
				var count = paper.Numbers.Max(p => p.Id) ?? 0;

				foreach(var number in numberList)
				{
					var value = number;
					var numbers = paper.Numbers.Find(x => x.Value == value);
					if(numbers != null)
					{
						numbers.Amount += amount;
						numbers.Busted += busted;
					}
					else
					{
						paper.Numbers.Add(new Number()
						{
							Id = ++count,
							Amount = amount,
							Busted = busted,
							Value = number
						});
					}
				}
				paper.Numbers = paper.Numbers.OrderBy(x => x.Value).ToList();
				TempData.Put("Paper", paper);
				return RedirectToAction(nameof(Create), new { selectedLotteries = string.Join(",", paper.SelectedLotteries), cc = true });
			}
			catch(Exception ex)
			{
				return RedirectToAction("Error", "Home", new { errorMsg = ex.Message, errorStack = ex.StackTrace });
			}
		}

		private static List<string> ParseNumberTokens(string rawValue)
		{
			return NumberSplitPattern.Split(rawValue ?? string.Empty)
				.Select(number => number.Trim())
				.Where(number => !string.IsNullOrWhiteSpace(number))
				.SelectMany(NormalizeNumberToken)
				.Where(number => NumberTokenPattern.IsMatch(number))
				.ToList();
		}

		private static IEnumerable<string> NormalizeNumberToken(string token)
		{
			if(token.Length == 1)
			{
				return new[] { token.PadLeft(2, '0') };
			}

			if(CompactNumberPattern.IsMatch(token) && token.Length % 2 == 0)
			{
				return Enumerable.Range(0, token.Length / 2)
					.Select(index => token.Substring(index * 2, 2));
			}

			return new[] { token };
		}

		// GET: LotteryController/Clear/
		public ActionResult Clear()
		{
			try
			{
				TempData.Put<Paper>("Paper", null);
				return RedirectToAction(nameof(Create));
			}
			catch(Exception ex)
			{
				return RedirectToAction("Error", "Home", new { errorMsg = ex.Message, errorStack = ex.StackTrace });
			}
		}

		#endregion

        [HttpGet]
        public IActionResult GetAvailableLotteries(DateTime drawDate)
        {
            UpdateLotteries(drawDate);

            var lotteries = _lotteries.Select(l => new
            {
                name = l.Name,
                order = l.Order,
                busted = l.Busted ?? false
            });

            return Json(lotteries);
        }

        private List<Lottery> GetLotteries()
		{
			var lotteries = _repository.Read("Lotteries", new LotteryModel());
			return lotteries.Lotteries;
		}

		private List<Paper> GetPapers()
		{
			var papers = _repository.Read("Papers", new PaperModel());
			return papers.Papers;
		}

		private void SetPapers(List<Paper> papers)
		{
			var paperModel = new PaperModel()
			{
				Papers = papers
			};
			_repository.Write("Papers", paperModel);
		}

		private List<Credit> GetCredits()
		{
			var credits = CashCreditStore.ReadCredits();
			return credits.Credits.ToList();
		}

		private void SetCredits(List<Credit> credits)
		{
			var creditModel = new CreditModel()
			{
				Credits = credits
			};
			CashCreditStore.WriteCredits(creditModel);
		}

		private List<Award> GetAwards()
		{
			var award = _repository.Read("Awards", new AwardModel());
			return award.Awards.ToList();
		}

		private void Add(int id, string lottery, double amount)
		{
			var credit = _credits.FirstOrDefault(x => x.Client.Id == id);
			if(credit is not null)
			{
				var creditLine = new CreditLine()
				{
					Id = credit?.CreditLines.LastOrDefault()?.Id + 1 ?? 1,
					CreatedDate = _timeProvider.GetLocalNow().DateTime,
					Description = "SORTEO: " + lottery,
					Amount = amount
				};

				if(credit != null && credit.CreditSummary != null)
				{
					credit.CreditLines.Add(creditLine);
					credit.CreditSummary.Total = credit.CreditSummary.Total + creditLine.Amount;
				}

				SetCredits(_credits);
			};
			return;
		}

		private void UpdateLotteries(DateTime date)
		{
			var drawDate = date.Date;
			var isToday = drawDate == _timeProvider.GetLocalNow().Date;

			_lotteries = _lotteries
				.Where(l => (!isToday || l.Hour.Add(TimeSpan.FromMinutes(-10)) > _timeProvider.GetLocalNow().DateTime.TimeOfDay) &&
							(l.Days?.Contains(drawDate.DayOfWeek.ToString()) ?? true))
				.OrderBy(l => l.Hour)
				.ToList();
		}

		private void UpdatePaper(Paper paper, string selectedLotteries, int? clientId, DateTime date)
		{
			paper.Id = _papers.LastOrDefault()?.Id + 1 ?? 1;
			paper.Lottery = selectedLotteries ?? paper.Lottery;
			paper.ClientId = clientId ?? paper.ClientId;
			paper.DrawDate = date;
			paper.CreationDate = date;
		}
	}
}
