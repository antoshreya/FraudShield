
namespace FraudShield.Entities
{
    public class RiskRule
    {
        // Private fields
        private int ruleID;
        private string ruleName = string.Empty;
        private decimal threshold;
        private bool active;

        // Public properties
        public int RuleID
        {
            get { return ruleID; }
            set
            {
                if (value <= 0)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(value),
                        "Rule ID must be greater than zero."
                    );
                }

                ruleID = value;
            }
        }

        public string RuleName
        {
            get { return ruleName; }
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    throw new ArgumentException(
                        "Rule name cannot be empty."
                    );
                }

                ruleName = value;
            }
        }

        public decimal Threshold
        {
            get { return threshold; }
            set
            {
                if (value <= 0)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(value),
                        "Threshold must be greater than zero."
                    );
                }

                threshold = value;
            }
        }

        public bool Active
        {
            get { return active; }
            set { active = value; }
        }

        // Default constructor
        public RiskRule()
        {
        }

        // Parameterized constructor
        public RiskRule(int ruleID, string ruleName, decimal threshold, bool active)
        {
            RuleID = ruleID;
            RuleName = ruleName;
            Threshold = threshold;
            Active = active;
        }
    }
}
