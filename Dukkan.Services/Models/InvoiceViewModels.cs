using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Dukkan.Services.Models
{
    public class InvoiceCreateViewModel
    {
        /// <summary>Empty when no customer was chosen (the cashier screen reads that as a walk-in sale).</summary>
        public Guid? CustomerId { get; set; }

        public string CustomerName { get; set; }

        [Range(0, 100, ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "InvalidDiscountRange")]
        public decimal InvoiceDiscountPct { get; set; } = 0;

        [MaxLength(1000)]
        public string Notes { get; set; }

        /// <summary>What the customer handed over; empty when it isn't recorded.</summary>
        public decimal? AmountPaid { get; set; }

        /// <summary>The customer paid the exact total, whatever it comes to (then AmountPaid isn't needed).</summary>
        public bool PaidExact { get; set; }

        /// <summary>See PaymentMethod. A card always pays the exact total.</summary>
        public string PaymentMethod { get; set; } = Dukkan.Data.Entities.PaymentMethod.Cash;

        public List<InvoiceItemViewModel> Items { get; set; } = new List<InvoiceItemViewModel>();
    }

    public class InvoiceItemViewModel
    {
        [Required]
        public Guid ProductId { get; set; }

        public string ProductName { get; set; }

        public decimal UnitPrice { get; set; }

        [Required]
        [Range(1, 9999, ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "InvalidQuantityRange")]
        public int Quantity { get; set; } = 1;

        [Range(0, 100, ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "InvalidDiscountRange")]
        public decimal DiscountPct { get; set; } = 0;

        public decimal DiscountAmt { get; set; }

        public decimal LineTotal { get; set; }
    }

    public class InvoiceListViewModel
    {
        public Guid Id { get; set; }
        public string InvoiceNumber { get; set; }
        public string CustomerName { get; set; }
        public DateTime InvoiceDate { get; set; }
        public decimal TotalAmount { get; set; }
        public string PaymentMethod { get; set; }
        public string Status { get; set; }
    }

    public class InvoiceDetailsViewModel
    {
        public Guid Id { get; set; }
        public string InvoiceNumber { get; set; }
        public string CustomerName { get; set; }
        public string CustomerPhone { get; set; }
        public string CustomerEmail { get; set; }
        public DateTime InvoiceDate { get; set; }
        public decimal SubTotal { get; set; }
        public decimal InvoiceDiscountPct { get; set; }
        public decimal InvoiceDiscountAmt { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal? AmountPaid { get; set; }
        public string PaymentMethod { get; set; }
        public Guid? ShiftId { get; set; }
        public string ShiftNumber { get; set; }
        public decimal? Change { get { return AmountPaid - TotalAmount; } }
        public string Notes { get; set; }
        public string Status { get; set; }
        public string CreatedBy { get; set; }
        public List<InvoiceItemViewModel> Items { get; set; }
    }
}