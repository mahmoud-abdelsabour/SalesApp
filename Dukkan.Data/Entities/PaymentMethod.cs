namespace Dukkan.Data.Entities
{
    /// <summary>How a sale was paid, as stored in the database. Chosen by hand until card machines are connected.</summary>
    public static class PaymentMethod
    {
        public const string Cash = "Cash";
        public const string Card = "Card";

        public static bool IsKnown(string method)
        {
            return method == Cash || method == Card;
        }
    }
}
