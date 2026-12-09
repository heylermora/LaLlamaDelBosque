using LaLlamaDelBosque.Models;
using LaLlamaDelBosque.Utils;

namespace LaLlamaDelBosque.Services;

public static class WorkerCatalog
{
    public static WorkerModel Read()
    {
        var catalog = JsonFile.ReadOrDefault("Workers", new WorkerModel
        {
            Workers = Constants.CurrentCollaborators.Select(name => new Worker { Name = name }).ToList()
        });

        // Keep the IDs assigned to existing entries and give legacy names stable IDs.
        var nextId = catalog.Workers.Select(worker => worker.Id).DefaultIfEmpty().Max() + 1;
        foreach(var worker in catalog.Workers.Where(worker => worker.Id <= 0))
            worker.Id = nextId++;
        return catalog;
    }
}
