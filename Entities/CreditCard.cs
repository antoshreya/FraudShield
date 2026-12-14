
namespace FraudShield.Entities
{
    public class CreditCard : PaymentInstrument
    {
        public override decimal CalculateRiskWeight()
        {
            return 20;
        }
    }
}
