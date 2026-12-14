namespace FraudShield.Entities
{
    public class Customer
    {
        private int customerID;
        private string firstName = string.Empty;
        private string lastName = string.Empty;
        private string email = string.Empty;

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

        public string FirstName
        {
            get { return firstName; }
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    throw new ArgumentException(
                        "First name cannot be empty."
                    );
                }

                firstName = value;
            }
        }

        public string LastName
        {
            get { return lastName; }
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    throw new ArgumentException(
                        "Last name cannot be empty."
                    );
                }

                lastName = value;
            }
        }

        public string Email
        {
            get { return email; }
            set
            {
                if (string.IsNullOrWhiteSpace(value) || !value.Contains("@") || !value.Contains("."))
                {
                    throw new ArgumentException(
                        "Please enter a valid email address."
                    );
                }

                email = value;
            }
        }

        public Customer()
        {
        }

        public Customer(int customerID, string firstName, string lastName, string email)
        {
            CustomerID = customerID;
            FirstName = firstName;
            LastName = lastName;
            Email = email;
        }
    }
}