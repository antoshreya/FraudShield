
namespace FraudShield.Entities
{
    public class Transaction
    {
        // Private fields
        private int transactionID;
        private int cardID;
        private int merchantID;
        private decimal amount;
        private DateTime occurredAt;
        private string status = "Pending";

        // Public properties
        public int TransactionID
        {
            get { return transactionID; }
            set
            {
                if (value <= 0)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(value),
                        "Transaction ID must be greater than zero."
                    );
                }

                transactionID = value;
            }
        }

        public int CardID
        {
            get { return cardID; }
            set
            {
                if (value <= 0)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(value),
                        "Card ID must be greater than zero."
                    );
                }

                cardID = value;
            }
        }

        public int MerchantID
        {
            get { return merchantID; }
            set
            {
                if (value <= 0)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(value),
                        "Merchant ID must be greater than zero."
                    );
                }

                merchantID = value;
            }
        }

        public decimal Amount
        {
            get { return amount; }
            set
            {
                if (value <= 0)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(value),
                        "Transaction amount must be greater than zero."
                    );
                }

                amount = value;
            }
        }

        public DateTime OccurredAt
        {
            get { return occurredAt; }
            set { occurredAt = value; }
        }

        public string Status
        {
            get { return status; }
            set { status = value; }
        }

        // Default constructor
        public Transaction()
        {
        }

        // Parameterized constructor
        public Transaction(int transactionID, int cardID, int merchantID,
                           decimal amount, DateTime occurredAt, string status)
        {
            TransactionID = transactionID;
            CardID = cardID;
            MerchantID = merchantID;
            Amount = amount;
            OccurredAt = occurredAt;
            Status = status;
        }
    }
}
