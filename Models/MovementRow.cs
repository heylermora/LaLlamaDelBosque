namespace LaLlamaDelBosque.Models;

public record MovementRow(string Kind, string? Id = null, string? Name = null, double? Amount = null, bool Verified = false);
