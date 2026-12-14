
namespace FraudShield.Entities
{
    public class Merchant
    {
        // Private fields
        private int merchantID;
        private string merchantName = string.Empty;
        private string category = string.Empty;

        // Merchant ID validation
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

        // Merchant Name validation
        public string MerchantName
        {
            get { return merchantName; }
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    throw new ArgumentException(
                        "Merchant name cannot be empty."
                    );
                }

                merchantName = value;
            }
        }

        // Category validation
        public string Category
        {
            get { return category; }
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    throw new ArgumentException(
                        "Merchant category cannot be empty."
                    );
                }

                category = value;
            }
        }

        // Default constructor
        public Merchant()
        {
        }

        // Parameterized constructor
        public Merchant(int merchantID, string merchantName, string category)
        {
            MerchantID = merchantID;
            MerchantName = merchantName;
            Category = category;
        }
    }
}
