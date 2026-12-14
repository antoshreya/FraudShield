
namespace FraudShield.Entities
{
    public class MerchantRiskSnapshot
    {
        public int MerchantID { get; set; }

        public int TotalTransactions { get; set; }

        public decimal TotalTransactionAmount { get; set; }

        public int FraudCount { get; set; }

        public decimal RiskScore { get; set; }
    }
}
