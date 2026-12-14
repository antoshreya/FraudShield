
namespace FraudShield.Exceptions
{
    public class CardBlockedException : Exception
    {
        public CardBlockedException(string message)
            : base(message)
        {
        }

        public CardBlockedException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
