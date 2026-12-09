using LaLlamaDelBosque.Models;
using LaLlamaDelBosque.Services;
using LaLlamaDelBosque.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LaLlamaDelBosque.Controllers;

[Authorize, CashCreditTransaction]
public class WorkerController : Controller
{
    public IActionResult Index() => View(WorkerCatalog.Read().Workers.OrderBy(worker => worker.Name).ToList());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Save(int? id, string? name, bool isActive)
    {
        if(!ModelState.IsValid)
            return BadRequest("El colaborador o su estado no es válido.");

        var catalog = WorkerCatalog.Read();
        var worker = id.HasValue ? catalog.Workers.FirstOrDefault(item => item.Id == id) : null;
        if(id.HasValue && worker is null)
            return NotFound();

        name = name?.Trim();
        if(string.IsNullOrWhiteSpace(name) || name.Length > 100
            || catalog.Workers.Any(item => item.Id != id && item.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            TempData["WorkerError"] = "Ingrese un nombre único de hasta 100 caracteres.";
            return RedirectToAction(nameof(Index));
        }

        if(worker is null)
        {
            worker = new Worker { Id = catalog.Workers.Select(item => item.Id).DefaultIfEmpty().Max() + 1 };
            catalog.Workers.Add(worker);
        }
        worker.Name = name;
        worker.IsActive = isActive;
        JsonFile.WriteAtomically("Workers", catalog);
        TempData["WorkerSuccess"] = "Colaborador guardado.";
        return RedirectToAction(nameof(Index));
    }
}
