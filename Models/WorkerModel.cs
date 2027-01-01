namespace LaLlamaDelBosque.Models
{
    public class WorkerModel
    {
        public List<Worker> Workers { get; set; } = new List<Worker>();
    }

    public class Worker
    {
        public int Id { get; set; }
        public bool IsActive { get; set; } = true;
        public string Name { get; set; } = "";
    }

}
