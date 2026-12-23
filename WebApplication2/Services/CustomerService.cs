using System;
using System.Collections.Generic;
using System.Linq;
using WebApplication2.Helpers;
using WebApplication2.Models.Data;
using WebApplication2.Models.Entities;
using WebApplication2.Models.ViewModels;
using WebApplication2.Services.Common;

namespace WebApplication2.Services
{
    /// <summary>One entry of an autocomplete / drop-down lookup.</summary>
    public class LookupItem
    {
        public Guid Id { get; set; }
        public string Text { get; set; }
    }

    public class CustomerService
    {
        private const int PageSize = 15;

        private readonly AppDbContext db;

        public CustomerService(AppDbContext db)
        {
            this.db = db;
        }

        public PagedResult<CustomerViewModel> GetPage(string search, int page)
        {
            var query = Matching(search)
                .Select(c => new CustomerViewModel
                {
                    Id = c.Id,
                    FullName = c.FullName,
                    Phone = c.Phone,
                    Email = c.Email,
                    Address = c.Address,
                    InvoiceCount = c.Invoices.Count()
                })
                .OrderBy(c => c.FullName);

            return PagedResult<CustomerViewModel>.Create(query, page, PageSize);
        }

        /// <summary>The customer for editing, or null when it doesn't exist / was deleted.</summary>
        public CustomerViewModel Get(Guid id)
        {
            var customer = db.Customers.FirstOrDefault(c => c.Id == id);
            if (customer == null)
                return null;

            return new CustomerViewModel
            {
                Id = customer.Id,
                FullName = customer.FullName,
                Phone = customer.Phone,
                Email = customer.Email,
                Address = customer.Address
            };
        }

        public ServiceResult Create(CustomerViewModel model)
        {
            if (PhoneExists(model.Phone, null))
                return ServiceResult.Fail(Resources.Labels.PhoneDuplicate, "Phone");

            db.Customers.Add(new Customer
            {
                FullName = model.FullName,
                Phone = model.Phone,
                Email = model.Email,
                Address = model.Address
            });
            db.SaveChanges();

            return ServiceResult.Ok();
        }

        public ServiceResult Update(Guid id, CustomerViewModel model)
        {
            if (PhoneExists(model.Phone, id))
                return ServiceResult.Fail(Resources.Labels.PhoneDuplicate, "Phone");

            var customer = db.Customers.FirstOrDefault(c => c.Id == id);
            if (customer == null)
                return ServiceResult.NotFound();

            customer.FullName = model.FullName;
            customer.Phone = model.Phone;
            customer.Email = model.Email;
            customer.Address = model.Address;
            db.SaveChanges();

            return ServiceResult.Ok();
        }

        /// <summary>Soft delete: the customer's invoices keep showing their name.</summary>
        public ServiceResult Delete(Guid id)
        {
            var customer = db.Customers.FirstOrDefault(c => c.Id == id);
            if (customer == null)
                return ServiceResult.Fail(LanguageHelper.T("Customer not found.", "العميل غير موجود."));

            customer.IsDeleted = true;
            db.SaveChanges();
            return ServiceResult.Ok(Resources.Labels.DeleteSuccess);
        }

        /// <summary>Top 10 matches by name or phone (invoice customer picker).</summary>
        public List<LookupItem> Search(string term)
        {
            return db.Customers
                .Where(c => c.FullName.Contains(term) || c.Phone.Contains(term))
                .Select(c => new LookupItem
                {
                    Id = c.Id,
                    Text = c.FullName + " - " + c.Phone
                })
                .Take(10)
                .ToList();
        }

        /// <summary>Every matching customer, for the Excel / PDF exports (no paging).</summary>
        public TableReport BuildTable(string search)
        {
            var rows = Matching(search)
                .OrderBy(c => c.FullName)
                .Select(c => new
                {
                    c.FullName,
                    c.Phone,
                    c.Email,
                    c.Address,
                    InvoiceCount = c.Invoices.Count(),
                    c.CreatedOn
                })
                .ToList();

            return new TableReport
            {
                Title = Resources.Labels.Customers,
                Subtitle = string.IsNullOrEmpty(search) ? null : Resources.Labels.Search + ": " + search,
                Columns = new List<ExcelColumn>
                {
                    new ExcelColumn(Resources.Labels.CustomerFullName),
                    new ExcelColumn(Resources.Labels.CustomerPhone),
                    new ExcelColumn(Resources.Labels.CustomerEmail),
                    new ExcelColumn(Resources.Labels.CustomerAddress),
                    new ExcelColumn(Resources.Labels.Invoices),
                    new ExcelColumn(LanguageHelper.T("Added on", "تاريخ الإضافة"), ExcelExportHelper.DateFormat)
                },
                Rows = rows.Select(r => new object[]
                {
                    r.FullName, r.Phone, r.Email, r.Address, r.InvoiceCount, AppTime.ToLocal(r.CreatedOn)
                }).ToList()
            };
        }

        // Customers, optionally filtered by name or phone (shared by the list and the exports)
        private IQueryable<Customer> Matching(string search)
        {
            var query = db.Customers.AsQueryable();

            if (!string.IsNullOrEmpty(search))
                query = query.Where(c => c.FullName.Contains(search) || c.Phone.Contains(search));

            return query;
        }

        /// <summary>The shared customer for counter sales with no named customer (created the first time it's needed).</summary>
        public Guid GetOrCreateWalkInId()
        {
            const string walkInPhone = "0000000000";

            var customer = db.Customers.FirstOrDefault(c => c.Phone == walkInPhone);
            if (customer == null)
            {
                customer = new Customer
                {
                    FullName = "Walk-in customer",
                    Phone = walkInPhone
                };
                db.Customers.Add(customer);
                db.SaveChanges();
            }

            return customer.Id;
        }

        private bool PhoneExists(string phone, Guid? excludeId)
        {
            return db.Customers.Any(c =>
                c.Phone == phone &&
                (!excludeId.HasValue || c.Id != excludeId.Value));
        }
    }
}
