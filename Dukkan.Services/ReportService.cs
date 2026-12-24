using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Dukkan.Data;
using Dukkan.Data.Entities;
using Dukkan.Data.Helpers;
using Dukkan.Services.Helpers;
using Dukkan.Services.Models;

namespace Dukkan.Services
{
    /// <summary>
    /// Sales reports (by date, customer, product). Only confirmed invoices count,
    /// as defined in <see cref="SalesQueries"/>.
    /// </summary>
    public class ReportService
    {
        private const int PageSize = 15;

        // The low-stock level comes from the saved setting unless a report is asked for another one
        private int SavedThreshold { get { return new SettingsService(db).GetLowStockThreshold(); } }

        // Row shapes for the grouped queries (so paging can run in the database)
        private class DateRow { public DateTime? Day { get; set; } public int Count { get; set; } public decimal Total { get; set; } }
        private class CustomerRow { public string Name { get; set; } public int Count { get; set; } public decimal Total { get; set; } }
        private class CategoryRow { public string Name { get; set; } public int Invoices { get; set; } public int Qty { get; set; } public decimal Revenue { get; set; } }
        private class ProductRow { public string Name { get; set; } public int Qty { get; set; } public decimal Revenue { get; set; } }
        private class ProfitRow { public string Name { get; set; } public int Qty { get; set; } public decimal Revenue { get; set; } public decimal Cost { get; set; } }
        private class InventoryRow { public string Name { get; set; } public string Category { get; set; } public int Stock { get; set; } public decimal Price { get; set; } public decimal Value { get; set; } }

        private readonly AppDbContext db;

        public ReportService(AppDbContext db)
        {
            this.db = db;
        }

        // ---------- pages ----------

        /// <summary>Summary cards, a headline per report and the daily trend for the period.</summary>
        public ReportsViewModel GetOverview(string from, string to)
        {
            using (db.IncludeDeleted())
            {
                DateTime f, t;
                ParseRange(from, to, out f, out t);

                var sales = db.ConfirmedInvoices(f, t);
                int invoiceCount = sales.Count();
                decimal revenue = sales.Sum(i => (decimal?)i.TotalAmount) ?? 0m;

                var days = DateGroups(f, t).ToList();
                var bestDay = days.OrderByDescending(r => r.Total).FirstOrDefault();
                var topCustomer = CustomerGroups(f, t).FirstOrDefault();
                var topProduct = ProductGroups(f, t).FirstOrDefault();
                var topCategory = CategoryGroups(f, t).FirstOrDefault();

                int lowThreshold = SavedThreshold;

                // profit of the chosen period (revenue after every discount minus cost)
                decimal netRevenue = NetRevenue(db.ConfirmedItems(f, t));
                decimal profit = netRevenue - Cost(db.ConfirmedItems(f, t));

                // this calendar month against the previous one (independent of the chosen period)
                var today = AppTime.Now.Date;
                var monthStart = new DateTime(today.Year, today.Month, 1);
                decimal thisMonth = db.ConfirmedInvoices(monthStart, monthStart.AddMonths(1).AddDays(-1)).Sum(i => (decimal?)i.TotalAmount) ?? 0m;
                decimal lastMonth = db.ConfirmedInvoices(monthStart.AddMonths(-1), monthStart.AddDays(-1)).Sum(i => (decimal?)i.TotalAmount) ?? 0m;

                return new ReportsViewModel
                {
                    From = f,
                    To = t,
                    InvoiceCount = invoiceCount,
                    TotalRevenue = revenue,
                    AverageInvoice = invoiceCount == 0 ? 0m : Math.Round(revenue / invoiceCount, 2),
                    ItemsSold = db.ConfirmedItems(f, t).Sum(x => (int?)x.Quantity) ?? 0,
                    BestDay = bestDay == null ? null : bestDay.Day.Value.ToString("yyyy-MM-dd"),
                    BestDayTotal = bestDay == null ? 0m : bestDay.Total,
                    TopCustomer = topCustomer == null ? null : topCustomer.Name,
                    TopCustomerTotal = topCustomer == null ? 0m : topCustomer.Total,
                    TopProduct = topProduct == null ? null : topProduct.Name,
                    TopProductRevenue = topProduct == null ? 0m : topProduct.Revenue,
                    TopCategory = topCategory == null ? null : topCategory.Name,
                    TopCategoryRevenue = topCategory == null ? 0m : topCategory.Revenue,
                    DateChart = DateChart(days),
                    TotalProfit = profit,
                    MarginPercent = netRevenue == 0 ? (decimal?)null : Math.Round(profit * 100 / netRevenue, 2),
                    ThisMonthSales = thisMonth,
                    MonthGrowthPercent = lastMonth == 0 ? (decimal?)null : Math.Round((thisMonth - lastMonth) * 100 / lastMonth, 2),
                    LowStockThreshold = lowThreshold,
                    LowStockCount = db.Products.Count(p => !p.IsDeleted && p.StockQuantity <= lowThreshold)
                };
            }
        }

        public ReportPageViewModel GetByDate(string from, string to, int page)
        {
            using (db.IncludeDeleted())
            {
                DateTime f, t;
                ParseRange(from, to, out f, out t);

                return new ReportPageViewModel
                {
                    Action = "ByDate", Type = "date", Icon = "calendar-dots", ChartKind = "line",
                    From = f, To = t,
                    Table = BuildDateTable(f, t, page),
                    // the chart covers every day in the period, not only the table page
                    Chart = DateChart(DateGroups(f, t).ToList())
                };
            }
        }

        public ReportPageViewModel GetByCustomer(string from, string to, int page)
        {
            using (db.IncludeDeleted())
            {
                DateTime f, t;
                ParseRange(from, to, out f, out t);

                return new ReportPageViewModel
                {
                    Action = "ByCustomer", Type = "customer", Icon = "user-focus", ChartKind = "bar",
                    From = f, To = t,
                    Table = BuildCustomerTable(f, t, page),
                    Chart = CustomerGroups(f, t).Take(10).ToList()
                        .Select(r => new ChartPoint { Label = r.Name, Value = r.Total }).ToList()
                };
            }
        }

        public ReportPageViewModel GetByProduct(string from, string to, int page)
        {
            using (db.IncludeDeleted())
            {
                DateTime f, t;
                ParseRange(from, to, out f, out t);

                return new ReportPageViewModel
                {
                    Action = "ByProduct", Type = "product", Icon = "barcode", ChartKind = "bar",
                    Note = LanguageHelper.T("Revenue is before invoice-level discount.", "الإيراد قبل خصم الفاتورة."),
                    From = f, To = t,
                    Table = BuildProductTable(f, t, page),
                    Chart = ProductGroups(f, t).Take(10).ToList()
                        .Select(r => new ChartPoint { Label = r.Name, Value = r.Revenue }).ToList()
                };
            }
        }

        public ReportPageViewModel GetByCategory(string from, string to, int page)
        {
            using (db.IncludeDeleted())
            {
                DateTime f, t;
                ParseRange(from, to, out f, out t);

                return new ReportPageViewModel
                {
                    Action = "ByCategory", Type = "category", Icon = "chart-donut", ChartKind = "bar",
                    Note = LanguageHelper.T("Revenue is before invoice-level discount.", "الإيراد قبل خصم الفاتورة."),
                    From = f, To = t,
                    Table = BuildCategoryTable(f, t, page),
                    Chart = CategoryGroups(f, t).Take(10).ToList()
                        .Select(r => new ChartPoint { Label = r.Name, Value = r.Revenue }).ToList()
                };
            }
        }

        /// <summary>A whole report (never paged) for the Excel / PDF exports. type: date | customer | product | category.</summary>
        public TableReport BuildTable(string type, string from, string to)
        {
            using (db.IncludeDeleted())
            {
                DateTime f, t;
                ParseRange(from, to, out f, out t);

                switch ((type ?? "").ToLowerInvariant())
                {
                    case "customer": return BuildCustomerTable(f, t, null);
                    case "product": return BuildProductTable(f, t, null);
                    case "category": return BuildCategoryTable(f, t, null);
                    default: return BuildDateTable(f, t, null);
                }
            }
        }

        // ---------- by period (week / month / year) ----------

        private class PeriodRow
        {
            public DateTime Start { get; set; }
            public DateTime End { get; set; }
            public int Count { get; set; }
            public decimal Total { get; set; }
            public decimal? Change { get; set; }         // against the previous period
            public decimal? ChangePercent { get; set; }  // null when there is no previous period or it had no sales
        }

        /// <summary>
        /// Sales grouped into weeks, months or years, each compared with the period before it.
        /// The range is widened to whole periods so the first and last rows are complete.
        /// </summary>
        public PeriodReportViewModel GetByPeriod(string granularity, string from, string to, int page)
        {
            using (db.IncludeDeleted())
            {
                string g = NormalizeGranularity(granularity);
                DateTime start, end;
                var rows = PeriodRows(g, from, to, out start, out end);

                var table = BuildPeriodTable(g, start, end, rows, page);

                decimal total = rows.Sum(r => r.Total);
                var best = rows.OrderByDescending(r => r.Total).FirstOrDefault();
                var latest = rows.LastOrDefault();

                return new PeriodReportViewModel
                {
                    Granularity = g,
                    From = start,
                    To = end,
                    TotalSales = total,
                    AveragePerPeriod = rows.Count == 0 ? 0m : Math.Round(total / rows.Count, 2),
                    BestPeriod = best == null || best.Total == 0 ? null : PeriodLabel(g, best),
                    BestPeriodSales = best == null ? 0m : best.Total,
                    LatestPeriod = latest == null ? null : PeriodLabel(g, latest),
                    LatestChangePercent = latest == null ? null : latest.ChangePercent,
                    Table = table,
                    // the chart covers every period, not only the table page
                    Chart = rows.Select(r => new ChartPoint { Label = PeriodChartLabel(g, r.Start), Value = r.Total }).ToList()
                };
            }
        }

        /// <summary>The whole period report (never paged) for the Excel / PDF exports.</summary>
        public TableReport BuildPeriodTable(string granularity, string from, string to)
        {
            using (db.IncludeDeleted())
            {
                string g = NormalizeGranularity(granularity);
                DateTime start, end;
                var rows = PeriodRows(g, from, to, out start, out end);
                return BuildPeriodTable(g, start, end, rows, null);
            }
        }

        private TableReport BuildPeriodTable(string g, DateTime start, DateTime end, List<PeriodRow> rows, int? page)
        {
            var table = new TableReport
            {
                Title = LanguageHelper.T("Sales by Period", "المبيعات حسب الفترة"),
                Subtitle = RangeText(start, end) + "  |  " + GranularityName(g),
                Columns = new List<ExcelColumn>
                {
                    new ExcelColumn(LanguageHelper.T("Period", "الفترة")),
                    new ExcelColumn(LanguageHelper.T("Invoices", "الفواتير")),
                    new ExcelColumn(LanguageHelper.T("Total Sales", "إجمالي المبيعات"), ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(LanguageHelper.T("Average Invoice", "متوسط الفاتورة"), ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(LanguageHelper.T("Change", "التغيير"), ExcelExportHelper.MoneyFormat, signed: true),
                    new ExcelColumn(LanguageHelper.T("Change %", "التغيير %"), ExcelExportHelper.MoneyFormat, signed: true)
                }
            };

            // Paged in memory: growth needs the neighbouring rows, and a period list is short
            // (the sales themselves are already summed per day in the database).
            var pageRows = PageInMemory(rows, page, table);
            table.Rows = pageRows.Select(r => new object[]
            {
                PeriodLabel(g, r),
                r.Count,
                r.Total,
                r.Count == 0 ? 0m : Math.Round(r.Total / r.Count, 2),
                r.Change,
                r.ChangePercent
            }).ToList();
            return table;
        }

        // Every period between the (widened) range ends, including periods with no sales
        private List<PeriodRow> PeriodRows(string g, string from, string to, out DateTime start, out DateTime end)
        {
            DateTime f, t;
            ParseRange(from, to, out f, out t);
            if (string.IsNullOrEmpty(from))
                f = DefaultPeriodStart(g, t);

            start = PeriodStart(g, f);
            end = PeriodEnd(g, t);

            var days = DateGroups(start, end).ToList();
            var totals = days
                .GroupBy(d => PeriodStart(g, d.Day.Value))
                .ToDictionary(x => x.Key, x => new { Count = x.Sum(d => d.Count), Total = x.Sum(d => d.Total) });

            var rows = new List<PeriodRow>();
            for (var p = start; p <= end; p = NextPeriod(g, p))
            {
                var hit = totals.ContainsKey(p) ? totals[p] : null;
                var row = new PeriodRow
                {
                    Start = p,
                    End = PeriodEnd(g, p),
                    Count = hit == null ? 0 : hit.Count,
                    Total = hit == null ? 0m : hit.Total
                };

                if (rows.Count > 0)
                {
                    var previous = rows[rows.Count - 1].Total;
                    row.Change = row.Total - previous;
                    row.ChangePercent = previous == 0 ? (decimal?)null : Math.Round((row.Total - previous) * 100 / previous, 2);
                }
                rows.Add(row);
            }
            return rows;
        }

        private static string NormalizeGranularity(string granularity)
        {
            switch ((granularity ?? "").ToLowerInvariant())
            {
                case "week": return "week";
                case "year": return "year";
                default: return "month";
            }
        }

        // When no start date is given: the last 12 weeks / 12 months / 5 years
        private static DateTime DefaultPeriodStart(string g, DateTime to)
        {
            switch (g)
            {
                case "week": return to.AddDays(-7 * 11);
                case "year": return new DateTime(to.Year, 1, 1).AddYears(-4);
                default: return new DateTime(to.Year, to.Month, 1).AddMonths(-11);
            }
        }

        // Weeks start on Sunday (Egypt)
        private static DateTime PeriodStart(string g, DateTime d)
        {
            d = d.Date;
            switch (g)
            {
                case "week": return d.AddDays(-(int)d.DayOfWeek);
                case "year": return new DateTime(d.Year, 1, 1);
                default: return new DateTime(d.Year, d.Month, 1);
            }
        }

        private static DateTime NextPeriod(string g, DateTime start)
        {
            switch (g)
            {
                case "week": return start.AddDays(7);
                case "year": return start.AddYears(1);
                default: return start.AddMonths(1);
            }
        }

        // Last day of the period that contains d
        private static DateTime PeriodEnd(string g, DateTime d)
        {
            return NextPeriod(g, PeriodStart(g, d)).AddDays(-1);
        }

        private static string PeriodLabel(string g, PeriodRow r)
        {
            // LRM marks keep dates in left-to-right order inside RTL text
            const string lrm = "\u200E";
            switch (g)
            {
                case "week": return lrm + r.Start.ToString("yyyy-MM-dd") + lrm + " – " + lrm + r.End.ToString("yyyy-MM-dd") + lrm;
                case "year": return r.Start.ToString("yyyy");
                default: return r.Start.ToString("yyyy-MM");
            }
        }

        private static string PeriodChartLabel(string g, DateTime start)
        {
            switch (g)
            {
                case "week": return start.ToString("MM/dd");
                case "year": return start.ToString("yyyy");
                default: return start.ToString("yyyy-MM");
            }
        }

        private static string GranularityName(string g)
        {
            switch (g)
            {
                case "week": return LanguageHelper.T("Weekly", "أسبوعي");
                case "year": return LanguageHelper.T("Yearly", "سنوي");
                default: return LanguageHelper.T("Monthly", "شهري");
            }
        }

        // Page of an in-memory list, with the same paging fields the database version sets
        private static List<T> PageInMemory<T>(List<T> all, int? page, TableReport table)
        {
            table.TotalRecords = all.Count;

            if (!page.HasValue)
                return all;

            int totalPages = Math.Max(1, (int)Math.Ceiling(all.Count / (double)PageSize));
            int current = Math.Min(Math.Max(1, page.Value), totalPages);

            table.PageSize = PageSize;
            table.TotalPages = totalPages;
            table.Page = current;

            return all.Skip((current - 1) * PageSize).Take(PageSize).ToList();
        }

        // ---------- profit & margin ----------

        /// <summary>
        /// Profit by product or category: revenue (after item and invoice discounts) minus the cost
        /// recorded on each sold line. Unlike the sales reports, revenue here already includes the
        /// invoice-level discount, so the total matches the invoices' totals.
        /// </summary>
        public ProfitReportViewModel GetProfit(string groupBy, string from, string to, int page)
        {
            using (db.IncludeDeleted())
            {
                DateTime f, t;
                ParseRange(from, to, out f, out t);
                string g = NormalizeProfitGroup(groupBy);

                var items = db.ConfirmedItems(f, t);
                decimal revenue = NetRevenue(items);
                decimal cost = Cost(items);

                return new ProfitReportViewModel
                {
                    GroupBy = g,
                    From = f,
                    To = t,
                    Revenue = revenue,
                    Cost = cost,
                    Profit = revenue - cost,
                    MarginPercent = revenue == 0 ? (decimal?)null : Math.Round((revenue - cost) * 100 / revenue, 2),
                    UncostedLines = items.Count(x => x.UnitCost == 0),
                    Table = BuildProfitTable(g, f, t, page),
                    Chart = ProfitGroups(g, f, t).Take(10).ToList()
                        .Select(r => new ChartPoint { Label = r.Name, Value = Math.Round(r.Revenue - r.Cost, 6) }).ToList()   // 6 = every decimal there can be
                };
            }
        }

        /// <summary>The whole profit report (never paged) for the Excel / PDF exports.</summary>
        public TableReport BuildProfitTable(string groupBy, string from, string to)
        {
            using (db.IncludeDeleted())
            {
                DateTime f, t;
                ParseRange(from, to, out f, out t);
                return BuildProfitTable(NormalizeProfitGroup(groupBy), f, t, null);
            }
        }

        private TableReport BuildProfitTable(string g, DateTime f, DateTime t, int? page)
        {
            var table = new TableReport
            {
                Title = LanguageHelper.T("Profit & Margin", "الربح والهامش"),
                Subtitle = RangeText(f, t) + "  |  " + (g == "category"
                    ? LanguageHelper.T("By category", "حسب الفئة")
                    : LanguageHelper.T("By product", "حسب المنتج")),
                Columns = new List<ExcelColumn>
                {
                    new ExcelColumn(g == "category" ? LanguageHelper.T("Category", "الفئة") : LanguageHelper.T("Product", "المنتج")),
                    new ExcelColumn(LanguageHelper.T("Quantity Sold", "الكمية المباعة")),
                    new ExcelColumn(LanguageHelper.T("Revenue", "الإيراد"), ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(LanguageHelper.T("Cost", "التكلفة"), ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(LanguageHelper.T("Profit", "الربح"), ExcelExportHelper.MoneyFormat, signed: true),
                    new ExcelColumn(LanguageHelper.T("Margin %", "الهامش %"), ExcelExportHelper.MoneyFormat, signed: true)
                }
            };

            var rows = Fetch(ProfitGroups(g, f, t), page, table);
            table.Rows = rows.Select(r => new object[]
            {
                r.Name,
                r.Qty,
                r.Revenue,
                r.Cost,
                r.Revenue - r.Cost,
                r.Revenue == 0 ? 0m : Math.Round((r.Revenue - r.Cost) * 100 / r.Revenue, 2)
            }).ToList();
            return table;
        }

        private IQueryable<ProfitRow> ProfitGroups(string g, DateTime f, DateTime t)
        {
            var items = db.ConfirmedItems(f, t);

            if (g == "category")
            {
                return items
                    .GroupBy(x => new { x.Product.CategoryId, x.Product.Category.NameEn })
                    .Select(grp => new ProfitRow
                    {
                        Name = grp.Key.NameEn,
                        Qty = grp.Sum(x => x.Quantity),
                        Revenue = grp.Sum(x => x.LineTotal * (1 - x.Invoice.InvoiceDiscountPct / 100m)),
                        Cost = grp.Sum(x => x.UnitCost * x.Quantity)
                    })
                    .OrderByDescending(r => r.Revenue - r.Cost).ThenBy(r => r.Name);
            }

            return items
                .GroupBy(x => new { x.ProductId, x.ProductName })
                .Select(grp => new ProfitRow
                {
                    Name = grp.Key.ProductName,
                    Qty = grp.Sum(x => x.Quantity),
                    Revenue = grp.Sum(x => x.LineTotal * (1 - x.Invoice.InvoiceDiscountPct / 100m)),
                    Cost = grp.Sum(x => x.UnitCost * x.Quantity)
                })
                .OrderByDescending(r => r.Revenue - r.Cost).ThenBy(r => r.Name);
        }

        private static decimal NetRevenue(IQueryable<InvoiceItem> items)
        {
            return items.Sum(x => (decimal?)(x.LineTotal * (1 - x.Invoice.InvoiceDiscountPct / 100m))) ?? 0m;
        }

        private static decimal Cost(IQueryable<InvoiceItem> items)
        {
            return items.Sum(x => (decimal?)(x.UnitCost * x.Quantity)) ?? 0m;
        }

        private static string NormalizeProfitGroup(string groupBy)
        {
            return string.Equals(groupBy, "category", StringComparison.OrdinalIgnoreCase) ? "category" : "product";
        }

        // ---------- inventory / low stock ----------

        /// <summary>
        /// Stock levels of active products: summary cards for the chosen category, the lowest-stock chart,
        /// and one page of the table (optionally only products at or below the threshold).
        /// </summary>
        public InventoryReportViewModel GetInventory(int? thresholdOrSaved, Guid? categoryId, bool lowOnly, int page)
        {
            int threshold = Math.Max(0, thresholdOrSaved ?? SavedThreshold);
            var scope = InventoryScope(categoryId);

            return new InventoryReportViewModel
            {
                Threshold = threshold,
                CategoryId = categoryId,
                LowOnly = lowOnly,
                Categories = new CategoryService(db).GetSelectList(categoryId),
                TotalProducts = scope.Count(),
                LowStockCount = scope.Count(p => p.StockQuantity <= threshold),
                OutOfStockCount = scope.Count(p => p.StockQuantity == 0),
                StockValue = scope.Sum(p => (decimal?)(p.Price * p.StockQuantity)) ?? 0m,
                Table = BuildInventoryTable(threshold, categoryId, lowOnly, page),
                // the products closest to running out (within the current filter)
                Chart = InventoryRows(threshold, categoryId, lowOnly).Take(10).ToList()
                    .Select(r => new ChartPoint { Label = r.Name, Value = r.Stock }).ToList()
            };
        }

        /// <summary>The whole inventory report (never paged) for the Excel / PDF exports.</summary>
        public TableReport BuildInventoryTable(int? thresholdOrSaved, Guid? categoryId, bool lowOnly)
        {
            return BuildInventoryTable(Math.Max(0, thresholdOrSaved ?? SavedThreshold), categoryId, lowOnly, null);
        }

        private TableReport BuildInventoryTable(int threshold, Guid? categoryId, bool lowOnly, int? page)
        {
            var subtitle = LanguageHelper.T("Low stock level", "حد انخفاض المخزون") + ": " + threshold;
            if (lowOnly)
                subtitle += "  |  " + LanguageHelper.T("Low stock only", "المخزون المنخفض فقط");

            var table = new TableReport
            {
                Title = LanguageHelper.T("Inventory & Low Stock", "المخزون والمخزون المنخفض"),
                Subtitle = subtitle,
                Columns = new List<ExcelColumn>
                {
                    new ExcelColumn(LanguageHelper.T("Product", "المنتج")),
                    new ExcelColumn(LanguageHelper.T("Category", "الفئة")),
                    new ExcelColumn(LanguageHelper.T("In Stock", "المخزون")),
                    new ExcelColumn(LanguageHelper.T("Unit Price", "سعر الوحدة"), ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(LanguageHelper.T("Stock Value", "قيمة المخزون"), ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(LanguageHelper.T("Status", "الحالة"))
                }
            };

            var rows = Fetch(InventoryRows(threshold, categoryId, lowOnly), page, table);
            table.Rows = rows.Select(r => new object[]
            {
                r.Name, r.Category, r.Stock, r.Price, r.Value, StockStatus(r.Stock, threshold)
            }).ToList();
            return table;
        }

        // Active products, optionally in one category
        private IQueryable<Product> InventoryScope(Guid? categoryId)
        {
            var query = db.Products.Where(p => !p.IsDeleted);

            if (categoryId.HasValue)
                query = query.Where(p => p.CategoryId == categoryId.Value);

            return query;
        }

        // Lowest stock first, then by name
        private IQueryable<InventoryRow> InventoryRows(int threshold, Guid? categoryId, bool lowOnly)
        {
            var query = InventoryScope(categoryId);

            if (lowOnly)
                query = query.Where(p => p.StockQuantity <= threshold);

            return query
                .Select(p => new InventoryRow
                {
                    Name = p.NameEn,
                    Category = p.Category.NameEn,
                    Stock = p.StockQuantity,
                    Price = p.Price,
                    Value = p.Price * p.StockQuantity
                })
                .OrderBy(r => r.Stock).ThenBy(r => r.Name);
        }

        private static string StockStatus(int stock, int threshold)
        {
            if (stock == 0) return LanguageHelper.T("Out of stock", "نفد المخزون");
            if (stock <= threshold) return LanguageHelper.T("Low", "منخفض");
            return LanguageHelper.T("OK", "جيد");
        }

        // ---------- tables ----------

        private TableReport BuildDateTable(DateTime f, DateTime t, int? page)
        {
            var table = new TableReport
            {
                Title = LanguageHelper.T("Sales by Date", "المبيعات حسب التاريخ"),
                Subtitle = RangeText(f, t),
                Columns = new List<ExcelColumn>
                {
                    new ExcelColumn(LanguageHelper.T("Date", "التاريخ"), ExcelExportHelper.DateFormat),
                    new ExcelColumn(LanguageHelper.T("Invoices", "الفواتير")),
                    new ExcelColumn(LanguageHelper.T("Total Sales", "إجمالي المبيعات"), ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(LanguageHelper.T("Average Invoice", "متوسط الفاتورة"), ExcelExportHelper.MoneyFormat)
                }
            };

            var rows = Fetch(DateGroups(f, t), page, table);
            table.Rows = rows.Select(r => new object[]
            {
                r.Day.Value, r.Count, r.Total, Math.Round(r.Total / r.Count, 2)
            }).ToList();
            return table;
        }

        private TableReport BuildCustomerTable(DateTime f, DateTime t, int? page)
        {
            var table = new TableReport
            {
                Title = LanguageHelper.T("Sales by Customer", "المبيعات حسب العميل"),
                Subtitle = RangeText(f, t),
                Columns = new List<ExcelColumn>
                {
                    new ExcelColumn(LanguageHelper.T("Customer", "العميل")),
                    new ExcelColumn(LanguageHelper.T("Invoices", "الفواتير")),
                    new ExcelColumn(LanguageHelper.T("Total Sales", "إجمالي المبيعات"), ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(LanguageHelper.T("Share %", "النسبة %"), ExcelExportHelper.MoneyFormat) { Share = true }
                }
            };

            // Share % is relative to the whole period, not just the visible page
            decimal grand = db.ConfirmedInvoices(f, t).Sum(i => (decimal?)i.TotalAmount) ?? 0m;

            var rows = Fetch(CustomerGroups(f, t), page, table);
            table.Rows = rows.Select(r => new object[]
            {
                r.Name, r.Count, r.Total, grand == 0 ? 0m : Math.Round(r.Total * 100 / grand, 2)
            }).ToList();
            return table;
        }

        private TableReport BuildProductTable(DateTime f, DateTime t, int? page)
        {
            var table = new TableReport
            {
                Title = LanguageHelper.T("Sales by Product", "المبيعات حسب المنتج"),
                Subtitle = RangeText(f, t) + "  |  " + LanguageHelper.T("Revenue is before invoice-level discount", "الإيراد قبل خصم الفاتورة"),
                Columns = new List<ExcelColumn>
                {
                    new ExcelColumn(LanguageHelper.T("Product", "المنتج")),
                    new ExcelColumn(LanguageHelper.T("Quantity Sold", "الكمية المباعة")),
                    new ExcelColumn(LanguageHelper.T("Revenue", "الإيراد"), ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(LanguageHelper.T("Share %", "النسبة %"), ExcelExportHelper.MoneyFormat) { Share = true }
                }
            };

            decimal grand = db.ConfirmedItems(f, t).Sum(x => (decimal?)x.LineTotal) ?? 0m;

            var rows = Fetch(ProductGroups(f, t), page, table);
            table.Rows = rows.Select(r => new object[]
            {
                r.Name, r.Qty, r.Revenue, grand == 0 ? 0m : Math.Round(r.Revenue * 100 / grand, 2)
            }).ToList();
            return table;
        }

        private TableReport BuildCategoryTable(DateTime f, DateTime t, int? page)
        {
            var table = new TableReport
            {
                Title = LanguageHelper.T("Sales by Category", "المبيعات حسب الفئة"),
                Subtitle = RangeText(f, t) + "  |  " + LanguageHelper.T("Revenue is before invoice-level discount", "الإيراد قبل خصم الفاتورة"),
                Columns = new List<ExcelColumn>
                {
                    new ExcelColumn(LanguageHelper.T("Category", "الفئة")),
                    new ExcelColumn(LanguageHelper.T("Invoices", "الفواتير")),
                    new ExcelColumn(LanguageHelper.T("Quantity Sold", "الكمية المباعة")),
                    new ExcelColumn(LanguageHelper.T("Revenue", "الإيراد"), ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(LanguageHelper.T("Share %", "النسبة %"), ExcelExportHelper.MoneyFormat) { Share = true }
                }
            };

            // Share % is relative to the whole period, not just the visible page
            decimal grand = db.ConfirmedItems(f, t).Sum(x => (decimal?)x.LineTotal) ?? 0m;

            var rows = Fetch(CategoryGroups(f, t), page, table);
            table.Rows = rows.Select(r => new object[]
            {
                r.Name, r.Invoices, r.Qty, r.Revenue, grand == 0 ? 0m : Math.Round(r.Revenue * 100 / grand, 2)
            }).ToList();
            return table;
        }

        // ---------- grouped queries ----------

        private IQueryable<DateRow> DateGroups(DateTime f, DateTime t)
        {
            return db.ConfirmedInvoices(f, t)
                .GroupBy(i => (DateTime?)i.InvoiceDate.Date)
                .Select(g => new DateRow { Day = g.Key, Count = g.Count(), Total = g.Sum(i => i.TotalAmount) })
                .OrderBy(r => r.Day);
        }

        private IQueryable<CustomerRow> CustomerGroups(DateTime f, DateTime t)
        {
            return db.ConfirmedInvoices(f, t)
                .GroupBy(i => new { i.CustomerId, i.Customer.FullName })
                .Select(g => new CustomerRow { Name = g.Key.FullName, Count = g.Count(), Total = g.Sum(i => i.TotalAmount) })
                .OrderByDescending(r => r.Total).ThenBy(r => r.Name);
        }

        private IQueryable<CategoryRow> CategoryGroups(DateTime f, DateTime t)
        {
            return db.ConfirmedItems(f, t)
                .GroupBy(x => new { x.Product.CategoryId, x.Product.Category.NameEn })
                .Select(g => new CategoryRow
                {
                    Name = g.Key.NameEn,
                    Invoices = g.Select(x => x.InvoiceId).Distinct().Count(),
                    Qty = g.Sum(x => x.Quantity),
                    Revenue = g.Sum(x => x.LineTotal)
                })
                .OrderByDescending(r => r.Revenue).ThenBy(r => r.Name);
        }

        private IQueryable<ProductRow> ProductGroups(DateTime f, DateTime t)
        {
            return db.ConfirmedItems(f, t)
                .GroupBy(x => new { x.ProductId, x.ProductName })
                .Select(g => new ProductRow { Name = g.Key.ProductName, Qty = g.Sum(x => x.Quantity), Revenue = g.Sum(x => x.LineTotal) })
                .OrderByDescending(r => r.Revenue).ThenBy(r => r.Name);
        }

        private static List<ChartPoint> DateChart(List<DateRow> days)
        {
            return days.Select(r => new ChartPoint { Label = r.Day.Value.ToString("MM/dd"), Value = r.Total }).ToList();
        }

        // ---------- helpers ----------

        // Applies Skip/Take in the database when a page is requested; page == null returns everything.
        private static List<T> Fetch<T>(IQueryable<T> ordered, int? page, TableReport table)
        {
            int total = ordered.Count();
            table.TotalRecords = total;

            if (!page.HasValue)
                return ordered.ToList();

            int totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
            int current = Math.Min(Math.Max(1, page.Value), totalPages);

            table.PageSize = PageSize;
            table.TotalPages = totalPages;
            table.Page = current;

            return ordered.Skip((current - 1) * PageSize).Take(PageSize).ToList();
        }

        // Dates arrive as yyyy-MM-dd (<input type="date">); default is the last 30 days.
        private static void ParseRange(string from, string to, out DateTime f, out DateTime t)
        {
            DateTime tmp;
            const string fmt = "yyyy-MM-dd";

            t = DateTime.TryParseExact(to, fmt, CultureInfo.InvariantCulture, DateTimeStyles.None, out tmp)
                ? tmp.Date : AppTime.Now.Date;
            f = DateTime.TryParseExact(from, fmt, CultureInfo.InvariantCulture, DateTimeStyles.None, out tmp)
                ? tmp.Date : t.AddDays(-29);

            if (f > t)
            {
                var swap = f; f = t; t = swap;
            }
        }

        private static string RangeText(DateTime f, DateTime t)
        {
            // LRM marks keep each date in left-to-right order inside RTL text
            const string lrm = "‎";
            return LanguageHelper.T("From", "من") + " " + lrm + f.ToString("yyyy-MM-dd") + lrm + " " +
                   LanguageHelper.T("to", "إلى") + " " + lrm + t.ToString("yyyy-MM-dd") + lrm;
        }
    }
}
