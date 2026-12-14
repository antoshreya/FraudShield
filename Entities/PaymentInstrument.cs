
namespace FraudShield.Entities
{
    public abstract class PaymentInstrument
    {
        public int CardID { get; set; }

        public abstract decimal CalculateRiskWeight();
    }
}
