
namespace FraudShield.Entities
{
    public class FraudFlag
    {
        // Private fields
        private int flagID;
        private int transactionID;
        private decimal riskScore;
        private string reason = string.Empty;
        private DateTime flaggedAt;
        private string reviewStatus = "Pending";

        // Public properties
        public int FlagID
        {
            get { return flagID; }
            set { flagID = value; }
        }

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

        public decimal RiskScore
        {
            get { return riskScore; }
            set
            {
                if (value < 0 || value > 100)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(value),
                        "Risk score must be between 0 and 100."
                    );
                }

                riskScore = value;
            }
        }

        public string Reason
        {
            get { return reason; }
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    throw new ArgumentException(
                        "Fraud reason cannot be empty."
                    );
                }

                reason = value;
            }
        }

        public DateTime FlaggedAt
        {
            get { return flaggedAt; }
            set { flaggedAt = value; }
        }

        public string ReviewStatus
        {
            get { return reviewStatus; }
            set { reviewStatus = value; }
        }

        // Default constructor
        public FraudFlag()
        {
        }

        // Parameterized constructor
        public FraudFlag(int flagID, int transactionID, decimal riskScore,
                         string reason, DateTime flaggedAt, string reviewStatus)
        {
            FlagID = flagID;
            TransactionID = transactionID;
            RiskScore = riskScore;
            Reason = reason;
            FlaggedAt = flaggedAt;
            ReviewStatus = reviewStatus;
        }
    }
}
