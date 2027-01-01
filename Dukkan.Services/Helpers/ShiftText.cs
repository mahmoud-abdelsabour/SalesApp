using Dukkan.Data.Entities;
using Dukkan.Services.Models;

namespace Dukkan.Services.Helpers
{
    /// <summary>Payment methods, cash movements and shift states as shown to the user, in their language.</summary>
    public static class ShiftText
    {
        public static string Payment(string method)
        {
            switch (method)
            {
                case PaymentMethod.Cash: return LanguageHelper.T("Cash", "نقدي");
                case PaymentMethod.Card: return LanguageHelper.T("Card", "بطاقة");
                default: return method;
            }
        }

        public static string Movement(string type)
        {
            switch (type)
            {
                case CashMovement.In: return LanguageHelper.T("Cash in", "إضافة نقدية");
                case CashMovement.Out: return LanguageHelper.T("Cash out", "سحب نقدية");
                case CashMovement.Refund: return LanguageHelper.T("Refund", "رد نقدية");
                default: return type;
            }
        }

        /// <summary>What a counted amount less the expected one is called.</summary>
        public static string Difference(decimal difference)
        {
            return difference < 0 ? LanguageHelper.T("Shortage", "عجز")
                 : difference > 0 ? LanguageHelper.T("Surplus", "زيادة")
                 : LanguageHelper.T("No difference", "لا يوجد فرق");
        }

        /// <summary>A choice of the shift list's filter.</summary>
        public static string State(string state)
        {
            switch (state)
            {
                case ShiftFilter.Open: return LanguageHelper.T("Open", "مفتوحة");
                case ShiftFilter.Closed: return LanguageHelper.T("Closed", "مغلقة");
                case ShiftFilter.Short: return LanguageHelper.T("With a shortage", "بها عجز");
                case ShiftFilter.Over: return LanguageHelper.T("With a surplus", "بها زيادة");
                default: return state;
            }
        }
    }
}
