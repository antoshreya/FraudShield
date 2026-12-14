
namespace FraudShield.Entities
{
    public class DebitCard : PaymentInstrument
    {
        public override decimal CalculateRiskWeight()
        {
            return 10;
        }
    }
}
