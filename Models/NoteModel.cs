using System.ComponentModel.DataAnnotations;

namespace LaLlamaDelBosque.Models
{
    public class NoteModel
    {
        public List<Note> Notes { get; set; } = new List<Note>();
    }

    public class CashRegisterModel
    {
        public int DataVersion { get; set; }
        public List<Note>? Notes { get; set; }
        public Dictionary<int, DateTime> PendingShiftExits { get; set; } = new();
        public Dictionary<string, List<ProviderExpense>> PendingProviders { get; set; } = new();
        public Dictionary<int, List<ProviderExpense>> ShiftProviders { get; set; } = new();
        public Dictionary<int, List<CashPrize>> ShiftPrizes { get; set; } = new();
        public CreditModel? Credits { get; set; }
        public List<CashRegisterClose> CashClosings { get; set; } = new List<CashRegisterClose>();
    }

    public class CashRegisterClose
    {
        public int Id { get; set; }
        public DateTime ShiftDate { get; set; } = DateTime.Today;
        public int? ScheduleId { get; set; }
        public DateTime? ActualExit { get; set; }
        public DateTime ClosedAt { get; set; }
        public int? WorkerId { get; set; }
        public string ClosedBy { get; set; } = "";

        public double InitialCash { get; set; }
        public double CashReceived { get; set; }
        public double FinalCash { get; set; }
        public double? CountedCash { get; set; }
        public double CashRemoved { get; set; }
        public double? DailyLotterySales { get; set; }
        public double BankDeposit { get; set; }
        public double PrizePayments { get; set; }
        public double AccountsReceivable { get; set; }
        public double ProviderInitialCash { get; set; }
        public double ProviderFinalCash { get; set; }
        public List<CashPrize>? Prizes { get; set; }
        public List<ProviderExpense> Providers { get; set; } = new List<ProviderExpense>();

        public double ProviderTotal => Math.Round(Providers.Sum(p => p.Amount), 2);
        public double ProviderPaidFromCash => Math.Round(Providers.Sum(p => p.FromMainCash), 2);
        public double ProviderPaidExternally => Math.Round(Providers.Sum(p => p.FromExternal), 2);
        public double ExpectedCash => Math.Round(InitialCash + CashReceived - (Prizes?.Sum(prize => prize.FromMainCash) ?? PrizePayments) - BankDeposit - ProviderPaidFromCash, 2);
        public double Difference => Math.Round((CountedCash ?? FinalCash) - ExpectedCash, 2);
        public double AllocationDifference => Math.Round((CountedCash ?? FinalCash) - FinalCash - CashRemoved, 2);
        public double ExpectedProviderCash => Math.Round(ProviderInitialCash - Providers.Sum(p => p.FromProviderFund) - (Prizes?.Sum(prize => prize.FromProviderFund) ?? 0), 2);
        public double ProviderDifference => Math.Round(ProviderFinalCash - ExpectedProviderCash, 2);
        public bool IsBalanced => Math.Abs(Difference) < 0.01 && Math.Abs(ProviderDifference) < 0.01 && Math.Abs(AllocationDifference) < 0.01;
    }

    public enum ProviderSource
    {
        ProviderFund,
        MainCash,
        External
    }

    public record PrizeCreditOption(int Id, string Name, double Balance, double AvailableForClose);

    public class CashPrize
    {
        public Guid? Id { get; set; }
        public string? AwardKey { get; set; }
        public string Name { get; set; } = "";
        public double CashPaid { get; set; }
        public double? ProviderFundAmount { get; set; }
        public double ExternalAmount { get; set; }
        public string ExternalReference { get; set; } = "";
        public double FromProviderFund => ProviderFundAmount ?? 0;
        public double FromMainCash => ProviderFundAmount.HasValue ? Math.Round(CashPaid - ProviderFundAmount.Value - ExternalAmount, 2) : CashPaid;
        public int? ClientId { get; set; }
        public double DebtOffset { get; set; }
    }

    public class ProviderExpense
    {
        public Guid? Id { get; set; }
        public double? ProviderFundAmount { get; set; }
        public double ExternalAmount { get; set; }
        public double MainCashAmount { get; set; }
        public double FromProviderFund => ProviderFundAmount ?? (Source == ProviderSource.ProviderFund ? Amount : 0);
        public double FromExternal => ProviderFundAmount.HasValue ? ExternalAmount : Source == ProviderSource.External ? Amount : 0;
        public double FromMainCash => ProviderFundAmount.HasValue ? MainCashAmount : Source == ProviderSource.MainCash ? Amount : 0;
        public string Name { get; set; } = "";
        public ProviderSource Source { get; set; }
        public string Reference { get; set; } = "";
        public double Amount { get; set; }
    }

    public enum NotePaymentMethod
    {
        SINPE = 1,
        Tarjeta = 2
    }

    public class Note
    {
        public int Id { get; set; }
        public int? CashCloseId { get; set; }
        public int? ScheduleId { get; set; }
        public string CustomerName { get; set; } = "";
        public int? CreditClientId { get; set; }

        [Required(ErrorMessage = "El campo es requerido")]
        [StringLength(50, ErrorMessage = "La longitud del título debe estar entre {2} y {1}.", MinimumLength = 2)]
        public string Title { get; set; } = "";

        [Required(ErrorMessage = "El campo es requerido")]
        [Range(10, 1000000, ErrorMessage = "El valor debe estar entre {1} y {2}.")]
        public double Value { get; set; }

        [Required(ErrorMessage = "El método de pago es requerido")]
        [Display(Name = "Método de pago")]
        public NotePaymentMethod PaymentMethod { get; set; } = NotePaymentMethod.SINPE;

        [Required(ErrorMessage = "El día de turno es requerido")]
        [DataType(DataType.Date)]
        [Display(Name = "Día de turno")]
        public DateTime ShiftDate { get; set; } = DateTime.Today;

        public bool IsVerified { get; set; }
    }
}
