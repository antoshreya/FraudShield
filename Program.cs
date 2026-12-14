using FraudShield.Main;

namespace FraudShield
{
    internal class Program
    {
        static async Task Main(string[] args)
        {
            await MainModule.RunAsync(args);
        }
    }
}
