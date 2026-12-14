namespace FraudShield.Entities
{
    public class Card
    {
        
       
     
        private string status= "Active";

        // Properties
        private int cardID;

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

        private int customerID;

        public int CustomerID
        {
            get { return customerID; }
            set
            {
                if (value <= 0)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(value),
                        "Customer ID must be greater than zero."
                    );
                }

                customerID = value;
            }
        }
        private string cardNumberMasked = string.Empty;

        public string CardNumberMasked
        {
            get { return cardNumberMasked; }
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    throw new ArgumentException(
                        "Masked card number cannot be empty."
                    );
                }

                cardNumberMasked = value;
            }
        }


        public string Status
        {
            get { return status; }
            set
            {
                if (value != "Active" && value != "Blocked")
                {
                    throw new ArgumentException(
                        "Card status must be Active or Blocked."
                    );
                }

                status = value;
            }
        }

        // Default constructor
        public Card()
        {
        }

        // Parameterized constructor
        public Card(int cardID, int customerID, string cardNumberMasked, string status)
        {
            CardID = cardID;
            CustomerID = customerID;
            CardNumberMasked = cardNumberMasked;
            Status = status;
        }
    }
}