// Fills a freshly created Dukkan database with about a year of realistic shop activity:
// staff, catalogue, customers, sales, cancellations, restocks, price changes and the matching
// audit log (sign-ins, exports, printing, refused pages...). Run it once, right after
// Update-Database on an empty database; it refuses to run when invoices already exist.
//
// Run (from the repository root; --dry only shows what it would add):
//   dotnet run tools/DemoData/DemoData.cs -- "Data Source=.;Initial Catalog=DukkanDB;Integrated Security=True;TrustServerCertificate=True" --dry
//
// Demo staff sign in with the same password as the seeded admin account.

#:project ../../Dukkan.Data/Dukkan.Data.csproj

using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using Microsoft.Data.SqlClient;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Dukkan.Data.Entities;
using Dukkan.Data.Helpers;
using Dukkan.Data.Security;

namespace DemoData
{
    class E
    {
        public Guid Id = SequentialGuid.NewGuid();
        public DateTime CreatedOn;
        public Guid CreatedBy;
        public DateTime? ModifiedOn;
        public Guid? ModifiedBy;
        public DateTime? DeletedOn;
        public Guid? DeletedBy;
        public bool IsDeleted;
        public bool Seeded;

        public static readonly string[] StampColumns = { "CreatedOn", "CreatedBy", "ModifiedOn", "ModifiedBy", "DeletedOn", "DeletedBy", "IsDeleted" };

        public object[] With(params object[] values)
        {
            return values.Select(N).Concat(new[] { (object)CreatedOn, CreatedBy, N(ModifiedOn), N(ModifiedBy), N(DeletedOn), N(DeletedBy), IsDeleted }).ToArray();
        }

        public static object N(object v) { return v ?? DBNull.Value; }
    }

    class Role : E { public string NameEn, NameAr, Description; public bool IsSystem; }
    class Perm : E { public Role Role; public string Key; }
    class Usr : E { public string Username, FullName, Email, Hash, Ip, Agent; public bool IsActive = true; public Role Role; }
    class Cat : E { public string NameEn, NameAr; }
    class Prod : E { public string NameEn, NameAr, Barcode; public Cat Category; public decimal Price, Cost; public int Stock; public double Weight; public bool RunsLow; }
    class Cust : E { public string FullName, Phone, Email, Address; public double Weight; public bool WalkIn; }
    class Setting : E { public string Key, Value; }
    class Line : E { public Prod Product; public decimal Price, Cost, Pct, Amt, Total; public int Qty; }
    class Inv : E { public string Number; public Cust Customer; public DateTime Date; public decimal Sub, Pct, Amt, Total; public decimal? Paid; public string Payment; public Drawer Shift; public string Status = "Confirmed"; public List<Line> Lines = new List<Line>(); }

    class Drawer : E { public string Number; public Usr User; public DateTime From, To; public decimal Opening, Cash; public decimal? Expected, Counted; public DateTime? ClosedOn; public Guid? ClosedBy; public string Note, Correction; }
    class Move : E { public Drawer Shift; public string Type, Reason; public decimal Amount; public Inv Invoice; }

    class Ch
    {
        [JsonProperty("field")] public string Field;
        [JsonProperty("old")] public string Old;
        [JsonProperty("new")] public string New;
        public Ch(string f, object o, object n) { Field = f; Old = Program.Text(o); New = Program.Text(n); }
    }

    class Audit
    {
        public Guid Id = SequentialGuid.NewGuid();
        public DateTime OccurredOn;
        public Guid RequestId;
        public Guid? UserId, EntityId, ParentId;
        public string UserName, Action, EntityType, ParentType, Label, Changes, Ip, Browser, Url;
    }

    class Program
    {
        static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
        static readonly Guid SystemId = new Guid("00000000-0000-0000-0000-000000000001");
        const string Hidden = "••••";
        const string ChromeWin = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
        const string EdgeWin = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0";
        const string Phone = "Mozilla/5.0 (Linux; Android 14; SM-A546E) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36";

        static readonly Random R = new Random(20261210);
        static readonly DateTime Start = new DateTime(2025, 12, 11);
        static readonly DateTime MonaHired = new DateTime(2026, 2, 25);
        static readonly DateTime SeniorRole = new DateTime(2026, 6, 1);
        static readonly DateTime YoussefLeft = new DateTime(2026, 9, 15);
        static DateTime now, end;

        static readonly List<Role> roles = new List<Role>();
        static readonly List<Perm> perms = new List<Perm>();
        static readonly List<Usr> users = new List<Usr>();
        static readonly List<Cat> cats = new List<Cat>();
        static readonly List<Prod> products = new List<Prod>();
        static readonly List<Cust> customers = new List<Cust>();
        static readonly List<Setting> settings = new List<Setting>();
        static readonly List<Inv> invoices = new List<Inv>();
        static readonly List<Drawer> drawers = new List<Drawer>();
        static readonly List<Move> moves = new List<Move>();
        static readonly List<Audit> audit = new List<Audit>();
        static readonly Dictionary<DateTime, List<Inv>> cancelsDue = new Dictionary<DateTime, List<Inv>>();
        static readonly Dictionary<Usr, List<DateTime>> active = new Dictionary<Usr, List<DateTime>>();
        static readonly HashSet<string> phones = new HashSet<string>();
        static readonly Dictionary<DateTime, int> numbers = new Dictionary<DateTime, int>();

        static Usr admin, sara, karim, youssef, mona;
        static Role administrator, manager, cashier, senior;
        static Cust walkIn;
        static string hash;

        static int Main(string[] args)
        {
            string conn = args.Length > 0 ? args[0] : "Data Source=.;Initial Catalog=DukkanDB;Integrated Security=True;TrustServerCertificate=True";
            bool dry = args.Contains("--dry");
            now = AppTime.Now.AddMinutes(-20);
            end = now.Date;

            using (var c = new SqlConnection(conn))
            {
                c.Open();
                if ((int)Scalar(c, null, "SELECT COUNT(*) FROM Invoices") > 0)
                {
                    Console.WriteLine("The database already has invoices: demo data is only added to a fresh database.");
                    return 1;
                }
                Load(c);
                Simulate();
                Shifts();
                Report();
                if (dry) return 0;

                using (var tx = c.BeginTransaction())
                {
                    Save(c, tx);
                    tx.Commit();
                }
                Console.WriteLine("Saved.");
            }
            return 0;
        }

        // ---------- loading what the seed created ----------

        static void Load(SqlConnection c)
        {
            hash = PasswordHelper.Hash("Admin@123");
            DateTime startUtc = AppTime.ToUtc(Start.AddHours(7));

            Read(c, "SELECT Id, NameEn, NameAr, Description, IsSystem FROM Roles", r => roles.Add(new Role { Id = r.GetGuid(0), NameEn = r.GetString(1), NameAr = r.GetString(2), Description = r.IsDBNull(3) ? null : r.GetString(3), IsSystem = r.GetBoolean(4), Seeded = true, CreatedOn = startUtc, CreatedBy = SystemId }));
            administrator = roles.Single(x => x.IsSystem);
            manager = roles.Single(x => x.NameEn == "Store Manager");
            cashier = roles.Single(x => x.NameEn == "Cashier");

            Read(c, "SELECT Id, Username, FullName, Email FROM Users", r => users.Add(new Usr { Id = r.GetGuid(0), Username = r.GetString(1), FullName = r.GetString(2), Email = r.IsDBNull(3) ? null : r.GetString(3), Role = administrator, Seeded = true, Ip = "192.168.1.10", Agent = ChromeWin }));
            admin = users.Single(u => u.Username == "admin");

            Read(c, "SELECT Id, NameEn, NameAr FROM Categories", r => cats.Add(new Cat { Id = r.GetGuid(0), NameEn = r.GetString(1), NameAr = r.GetString(2), Seeded = true, CreatedOn = startUtc, CreatedBy = SystemId }));
            Read(c, "SELECT Id, NameEn, NameAr, CategoryId, Price, CostPrice, StockQuantity FROM Products", r =>
            {
                var cat = cats.Single(x => x.Id == r.GetGuid(3));
                products.Add(new Prod { Id = r.GetGuid(0), NameEn = r.GetString(1), NameAr = r.GetString(2), Category = cat, Price = r.GetDecimal(4), Cost = r.GetDecimal(5), Stock = r.GetInt32(6), Seeded = true, CreatedOn = startUtc, CreatedBy = SystemId, Weight = Demand(cat.NameEn) });
            });
            Read(c, "SELECT Id, FullName, Phone, Email, Address FROM Customers", r =>
            {
                customers.Add(new Cust { Id = r.GetGuid(0), FullName = r.GetString(1), Phone = r.GetString(2), Email = r.IsDBNull(3) ? null : r.GetString(3), Address = r.IsDBNull(4) ? null : r.GetString(4), Seeded = true, CreatedOn = startUtc, CreatedBy = SystemId, Weight = 2 + R.NextDouble() * 4 });
                phones.Add(r.GetString(2));
            });
            Read(c, "SELECT Id, [Key], Value FROM AppSettings", r => settings.Add(new Setting { Id = r.GetGuid(0), Key = r.GetString(1), Value = r.GetString(2), Seeded = true, CreatedOn = startUtc, CreatedBy = SystemId }));
        }

        static double Demand(string category)
        {
            switch (category)
            {
                case "Groceries": case "Beverages": return 3;
                case "Snacks": return 2.5;
                case "Home": case "Personal Care": return 1.5;
                case "Baby Care": return 1.2;
                case "Stationery": return 1;
                default: return 0.6;
            }
        }

        // ---------- the year ----------

        static void Simulate()
        {
            for (var day = Start; day <= end; day = day.AddDays(1))
            {
                active.Clear();
                var events = new List<Tuple<DateTime, Action>>();
                Action<DateTime, Action> at = (t, a) => events.Add(Tuple.Create(t, a));

                if (day == Start) FirstDay(at);
                OneOffs(day, at);

                if (day != Start && day.DayOfWeek != DayOfWeek.Friday)
                {
                    var t = day.AddHours(day.DayOfWeek == DayOfWeek.Saturday ? 9 : 11).AddMinutes(10);
                    at(t, () => Restock(t, 15));
                }

                if (SaraOn(day.AddHours(12)) && R.NextDouble() < 0.28)
                    at(SaraTime(day), () => NewCustomer(sara, SaraTime(day)));
                if (day >= SeniorRole && R.NextDouble() < 0.06)
                    at(day.AddHours(17 + R.Next(5)).AddMinutes(R.Next(60)), () => { var t = day.AddHours(18); if (Cashier(t) == mona) NewCustomer(mona, t); });

                Routine(day, at);
                foreach (var t in SaleTimes(day))
                {
                    var time = t;
                    at(time, () => Sale(time));
                }

                List<Inv> due;
                if (cancelsDue.TryGetValue(day, out due))
                    foreach (var inv in due)
                    {
                        var i = inv;
                        var t = day.AddHours(day.DayOfWeek == DayOfWeek.Saturday ? 10 : 12).AddMinutes(R.Next(30, 300));
                        at(t, () => Cancel(i, t));
                    }

                foreach (var e in events.Where(e => e.Item1 <= now).OrderBy(e => e.Item1))
                    e.Item2();

                Sessions(day);
            }
        }

        static void FirstDay(Action<DateTime, Action> at)
        {
            at(Start.AddHours(7).AddMinutes(30), () =>
            {
                var t = Start.AddHours(7).AddMinutes(30);
                sara = NewUser(t, "sara", "Sara Mahmoud", manager, "192.168.1.31", EdgeWin);
                karim = NewUser(t.AddMinutes(2), "karim", "Karim Adel", cashier, "192.168.1.20", ChromeWin);
                youssef = NewUser(t.AddMinutes(4), "youssef", "Youssef Samir", cashier, "192.168.1.20", ChromeWin);
            });
            at(Start.AddHours(7).AddMinutes(50), () =>
            {
                var t = Start.AddHours(7).AddMinutes(50);
                Catalogue(t);
                for (int i = 0; i < 40; i++)
                    NewCustomer(sara, t.AddMinutes(10 + i / 2.0));
            });
            var opening = Start.AddHours(8).AddMinutes(40);
            at(opening, () => Restock(opening, 50));
        }

        static void OneOffs(DateTime day, Action<DateTime, Action> at)
        {
            if (day == MonaHired)
                at(day.AddHours(10), () => mona = NewUser(day.AddHours(10), "mona", "Mona Fathy", cashier, "192.168.1.20", ChromeWin));

            if (day == new DateTime(2026, 3, 5))
                at(day.AddHours(12), () =>
                {
                    var t = day.AddHours(12);
                    NewProduct(t, sara, "Energy Drink", "مشروب طاقة", "6220001015177", "Beverages", 35, 25, 60);
                    NewProduct(t.AddMinutes(3), sara, "Green Tea (25)", "شاي أخضر (25 كيس)", "6220001015306", "Groceries", 50, 36, 40);
                    NewProduct(t.AddMinutes(6), sara, "Popcorn", "فشار", "2007309148561", "Snacks", 15, 10, 80);
                    PrintLabels(t.AddMinutes(8), 82, 3);   // one for each shelf, and every bag of popcorn
                });

            if (day == new DateTime(2026, 4, 5))
                at(day.AddHours(21), () => ChangeSetting(day.AddHours(21), "LowStockThreshold", "15"));
            if (day == new DateTime(2026, 6, 20))
                at(day.AddHours(21), () => ChangeSetting(day.AddHours(21), "LowStockThreshold", "10"));

            if (day == SeniorRole)
                at(day.AddHours(20).AddMinutes(30), () => CreateSeniorRole(day.AddHours(20).AddMinutes(30)));

            if (day == new DateTime(2026, 7, 1))
                at(day.AddHours(12), () =>
                {
                    var t = day.AddHours(12);
                    NewCategory(t, sara, "Baby Care", "مستلزمات الأطفال");
                    NewProduct(t.AddMinutes(4), sara, "Baby Diapers (40)", "حفاضات أطفال (40)", "6220001015566", "Baby Care", 320, 260, 30);
                    NewProduct(t.AddMinutes(7), sara, "Baby Wipes", "مناديل مبللة للأطفال", "6220001015696", "Baby Care", 55, 38, 50, runsLow: true);
                    NewProduct(t.AddMinutes(10), sara, "Baby Shampoo", "شامبو أطفال", "6220001015825", "Baby Care", 85, 60, 30);
                    PrintLabels(t.AddMinutes(12), 3, 3);
                });

            if (day == new DateTime(2026, 8, 10))
                at(day.AddHours(13), () => DeleteProduct(day.AddHours(13), "HDMI Cable 2m"));

            if (day == YoussefLeft)
                at(day.AddHours(20), () => Deactivate(day.AddHours(20), youssef));

            if (day == new DateTime(2026, 5, 12) || day == new DateTime(2026, 10, 3))
                at(day.AddHours(14), () => DeleteCustomer(day.AddHours(14)));

            if (day.Day == 20 && SaraOn(day.AddHours(15)))
                at(day.AddHours(15), () => EditCustomer(day.AddHours(15)));

            if (day.Day == 1 && (day.Month == 2 || day.Month == 4 || day.Month == 7 || day.Month == 10))
                at(day.AddHours(11).AddMinutes(30), () => RaisePrices(day.AddHours(11).AddMinutes(30)));
        }

        // exports, refused pages and the odd failed sign-in
        static void Routine(DateTime day, Action<DateTime, Action> at)
        {
            string from = day.AddDays(-30).ToString("yyyy-MM-dd"), to = day.ToString("yyyy-MM-dd");

            if (day.DayOfWeek == DayOfWeek.Sunday)
                at(day.AddHours(20).AddMinutes(30), () => Event(day.AddHours(20).AddMinutes(30), admin, "ExportExcel", "Reports/Export?type=date&from=" + from + "&to=" + to));
            if (day.Day == 1)
            {
                var last = day.AddMonths(-1);
                at(day.AddHours(21), () => Event(day.AddHours(21), admin, "ExportPdf", "Reports/ExportProfitPdf?groupBy=product&from=" + last.ToString("yyyy-MM-dd") + "&to=" + day.AddDays(-1).ToString("yyyy-MM-dd")));
            }
            if (day.Day == 7)
            {
                // late-night check from home
                var t = day.AddHours(1).AddMinutes(R.Next(20, 80));
                at(t, () => Event(t, admin, "ExportExcel", "Invoices/Export?dateFrom=" + day.AddDays(-7).ToString("yyyy-MM-dd") + "&dateTo=" + day.AddDays(-1).ToString("yyyy-MM-dd"), ip: "41.234.18.77", agent: Phone));
            }
            if (day.DayOfWeek == DayOfWeek.Thursday)
            {
                at(day.AddHours(18), () => Event(day.AddHours(18), sara, "ExportExcel", "Reports/ExportInventory?lowOnly=true"));
                if (R.NextDouble() < 0.3)
                    at(day.AddHours(18).AddMinutes(5), () => Event(day.AddHours(18).AddMinutes(5), sara, "ExportPdf", "Invoices/ExportPdf?dateFrom=" + day.AddDays(-6).ToString("yyyy-MM-dd") + "&dateTo=" + to));
            }
            if (R.NextDouble() < 0.07)
            {
                var t = day.AddHours(9 + R.Next(13)).AddMinutes(R.Next(60));
                at(t, () =>
                {
                    var who = Cashier(t);
                    if (who.Role == cashier)
                    {
                        var path = new[] { "/Reports/Index", "/Home/Index", "/Customers/Index", "/Products/Index" }[R.Next(4)];
                        Event(t, who, "AccessDenied", path, url: path);
                    }
                });
            }
            if (R.NextDouble() < 0.03)
            {
                var t = day.AddHours(R.Next(24)).AddMinutes(R.Next(60));
                at(t, () => Log(t, Guid.NewGuid(), null, "LoginFailed", "/Auth/Login", userName: new[] { "cashier", "test", "administrator", "manager" }[R.Next(4)], ip: "192.168.1.20", agent: ChromeWin));
            }
        }

        // ---------- staff on duty ----------

        static bool SaraOn(DateTime t)
        {
            if (t.DayOfWeek == DayOfWeek.Friday) return false;
            return t.DayOfWeek == DayOfWeek.Saturday ? t.Hour >= 9 && t.Hour < 17 : t.Hour >= 11 && t.Hour < 19;
        }

        static DateTime SaraTime(DateTime day)
        {
            return day.AddHours(day.DayOfWeek == DayOfWeek.Saturday ? 9.5 : 11.5).AddMinutes(R.Next(0, 400));
        }

        static Usr Cashier(DateTime t)
        {
            var day = t.Date;
            if (t.Hour < 16)
                return day.DayOfWeek == DayOfWeek.Saturday ? sara : karim;

            if (day < MonaHired) return day.DayOfWeek == DayOfWeek.Monday ? karim : youssef;
            if (day < YoussefLeft) return day.DayOfYear % 2 == 0 ? mona : youssef;
            return day.DayOfWeek == DayOfWeek.Wednesday ? karim : mona;
        }

        static IEnumerable<DateTime> SaleTimes(DateTime day)
        {
            double growth = 0.7 + 0.6 * (day - Start).TotalDays / 365;
            double week = day.DayOfWeek == DayOfWeek.Friday ? 1.45 : day.DayOfWeek == DayOfWeek.Thursday ? 1.25 : day.DayOfWeek == DayOfWeek.Saturday ? 1.1 : day.DayOfWeek == DayOfWeek.Sunday ? 0.9 : 1;
            double season = day.Month == 12 ? 1.15 : day.Month == 1 ? 1.05 : day.Month == 3 ? 1.2 : day.Month == 7 || day.Month == 8 ? 0.9 : 1;
            if (day >= new DateTime(2026, 2, 18) && day <= new DateTime(2026, 3, 19)) season = 1.25;   // Ramadan evenings

            int n = (int)Math.Round(12 * growth * week * season * (0.75 + 0.5 * R.NextDouble()));
            int[] hours = { 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22 };
            int[] weights = { 3, 4, 5, 7, 7, 6, 5, 5, 6, 8, 9, 9, 8, 5 };

            for (int i = 0; i < n; i++)
            {
                int h = R.NextDouble() < 0.005 ? 23 : hours[Pick(weights)];
                yield return day.AddHours(h).AddMinutes(R.Next(60)).AddSeconds(R.Next(60));
            }
        }

        // ---------- selling ----------

        static void Sale(DateTime t)
        {
            var u = Cashier(t);
            if (SaraOn(t) && R.NextDouble() < 0.06) u = sara;

            var stocked = products.Where(p => !p.IsDeleted && p.Stock > 0 && p.CreatedOn <= AppTime.ToUtc(t)).ToList();
            if (stocked.Count == 0) return;

            string url = u == sara && R.NextDouble() < 0.3 ? "/Invoices/Create" : "/Pos/Checkout";
            var req = Guid.NewGuid();

            Cust c = null;
            if (R.NextDouble() >= 0.45)
                c = Weighted(customers.Where(x => !x.IsDeleted && !x.WalkIn && x.CreatedOn <= AppTime.ToUtc(t)).ToList(), x => x.Weight);
            if (c == null) c = WalkIn(t, u, req, url);

            var inv = new Inv { Customer = c, Date = t };
            int count = Pick(new[] { 35, 30, 20, 10, 5 }) + 1;
            for (int i = 0; i < count; i++)
            {
                var p = Weighted(stocked.Where(x => inv.Lines.All(l => l.Product != x)).ToList(), x => x.Weight);
                if (p == null) break;

                int qty = p.Price < 30 ? R.Next(1, 7) : R.NextDouble() < 0.8 ? 1 : R.Next(2, 4);
                qty = Math.Min(qty, p.Stock);
                decimal pct = R.NextDouble() < 0.06 ? (R.NextDouble() < 0.5 ? 5 : 10) : 0;
                decimal gross = p.Price * qty, amt = Math.Round(gross * pct / 100, 2);
                inv.Lines.Add(new Line { Product = p, Price = p.Price, Cost = p.Cost, Qty = qty, Pct = pct, Amt = amt, Total = gross - amt });
            }

            inv.Sub = inv.Lines.Sum(l => l.Total);
            inv.Pct = R.NextDouble() < (c.WalkIn ? 0.04 : 0.12) ? new decimal[] { 5, 10, 15 }[R.Next(3)] : 0;
            inv.Amt = Math.Round(inv.Sub * inv.Pct / 100, 2);
            inv.Total = inv.Sub - inv.Amt;
            int n;
            numbers.TryGetValue(t.Date, out n);
            numbers[t.Date] = ++n;
            inv.Number = "INV-" + t.ToString("yyyyMMdd") + "-" + n.ToString("D4");

            Created(inv, u, t);
            invoices.Add(inv);
            Log(t, req, u, "Create", url, "Invoice", inv.Id, inv.Number, new List<Ch>
            {
                new Ch("InvoiceNumber", null, inv.Number), new Ch("Customer", null, c.FullName), new Ch("InvoiceDate", null, t),
                new Ch("SubTotal", null, inv.Sub), new Ch("InvoiceDiscountPct", null, inv.Pct), new Ch("InvoiceDiscountAmt", null, inv.Amt),
                new Ch("TotalAmount", null, inv.Total), new Ch("Status", null, inv.Status)
            });

            foreach (var l in inv.Lines)
            {
                Created(l, u, t);
                Log(t, req, u, "Create", url, "InvoiceItem", l.Id, inv.Number + " · " + l.Product.NameEn, new List<Ch>
                {
                    new Ch("ProductName", null, l.Product.NameEn), new Ch("UnitPrice", null, l.Price), new Ch("UnitCost", null, l.Cost),
                    new Ch("Quantity", null, l.Qty), new Ch("DiscountPct", null, l.Pct), new Ch("DiscountAmt", null, l.Amt), new Ch("LineTotal", null, l.Total)
                }, "Invoice", inv.Id);
            }
            foreach (var l in inv.Lines)
                SetStock(l.Product, l.Product.Stock - l.Qty, u, t, req, url);

            if (url == "/Invoices/Create" || R.NextDouble() < 0.35)
                Log(t.AddSeconds(4), Guid.NewGuid(), u, "Print", "/Invoices/Print/" + inv.Id, "Invoice", inv.Id, inv.Number);

            // about 2% are cancelled later by someone allowed to
            if (R.NextDouble() < 0.02)
            {
                Due(t.Date.AddDays(R.NextDouble() < 0.8 ? 1 : 2), inv);
            }
        }

        static Usr Canceller(DateTime t)
        {
            if (SaraOn(t)) return sara;
            if (t.Date >= SeniorRole && Cashier(t) == mona) return mona;
            return null;
        }

        static void Due(DateTime day, Inv inv)
        {
            if (!cancelsDue.ContainsKey(day)) cancelsDue[day] = new List<Inv>();
            cancelsDue[day].Add(inv);
        }

        static void Cancel(Inv inv, DateTime t)
        {
            if (inv.Status == "Cancelled") return;
            var by = Canceller(t);
            if (by == null)
            {
                if (t.DayOfWeek == DayOfWeek.Friday) by = admin;
                else { Due(t.Date.AddDays(1), inv); return; }
            }

            var req = Guid.NewGuid();
            string url = "/Invoices/Cancel/" + inv.Id;
            inv.Status = "Cancelled";
            Touched(inv, by, t);
            Log(t, req, by, "Cancel", url, "Invoice", inv.Id, inv.Number, new List<Ch> { new Ch("Status", "Confirmed", "Cancelled") });
            foreach (var l in inv.Lines)
                SetStock(l.Product, l.Product.Stock + l.Qty, by, t, req, url);
        }

        static Cust WalkIn(DateTime t, Usr u, Guid req, string url)
        {
            if (walkIn != null) return walkIn;
            walkIn = new Cust { FullName = "Walk-in customer", Phone = "0000000000", WalkIn = true };
            Created(walkIn, u, t);
            customers.Add(walkIn);
            Log(t, req, u, "Create", url, "Customer", walkIn.Id, walkIn.FullName, new List<Ch> { new Ch("FullName", null, walkIn.FullName), new Ch("Phone", null, walkIn.Phone) });
            return walkIn;
        }

        // ---------- stock and catalogue ----------

        static void SetStock(Prod p, int stock, Usr by, DateTime t, Guid req, string url)
        {
            Log(t, req, by, "Update", url, "Product", p.Id, p.NameEn, new List<Ch> { new Ch("StockQuantity", p.Stock, stock) });
            p.Stock = stock;
            Touched(p, by, t);
        }

        static void Restock(DateTime t, int level)
        {
            bool opening = level > 15, lastWeeks = (end - t.Date).TotalDays < 40;

            foreach (var p in products.Where(x => !x.IsDeleted && x.CreatedOn <= AppTime.ToUtc(t) && x.Stock <= level).ToList())
            {
                if (!opening && R.NextDouble() > 0.75) continue;
                if (p.RunsLow && lastWeeks) continue;   // left to run low, so the stock alerts have something to show

                int add = p.Price > 150 ? R.Next(10, 31) : R.Next(40, 121);
                t = t.AddMinutes(1);
                SetStock(p, p.Stock + add, sara, t, Guid.NewGuid(), "/Products/Edit/" + p.Id);
            }
        }

        static void RaisePrices(DateTime t)
        {
            foreach (var p in products.Where(x => !x.IsDeleted && x.CreatedOn <= AppTime.ToUtc(t)).OrderBy(x => R.Next()).Take(4))
            {
                decimal factor = 1 + R.Next(5, 13) / 100m;
                decimal price = Math.Round(p.Price * factor * 2, MidpointRounding.AwayFromZero) / 2, cost = Math.Round(p.Cost * factor * 2, MidpointRounding.AwayFromZero) / 2;
                t = t.AddMinutes(2);
                Log(t, Guid.NewGuid(), sara, "Update", "/Products/Edit/" + p.Id, "Product", p.Id, p.NameEn, new List<Ch> { new Ch("Price", p.Price, price), new Ch("CostPrice", p.Cost, cost) });
                p.Price = price;
                p.Cost = cost;
                Touched(p, sara, t);
            }
            PrintLabels(t.AddMinutes(3), 8, 4);   // the new prices, for the shelf and the store room
        }

        static void PrintLabels(DateTime t, int labels, int products)
        {
            Event(t, sara, "Print", labels + "|" + products, "/Products/LabelsPrinted");
            Active(sara, t);
        }

        static void Catalogue(DateTime t)
        {
            NewCategory(t, sara, "Beverages", "مشروبات");
            NewCategory(t.AddMinutes(1), sara, "Personal Care", "عناية شخصية");
            NewCategory(t.AddMinutes(2), sara, "Snacks", "سناكس");

            var list = new object[][]
            {
                new object[] { "Power Bank 10000mAh", "باور بانك 10000 مللي أمبير", "6220001011407", "Electronics", 450, 330 },
                new object[] { "HDMI Cable 2m", "كابل HDMI 2 متر", "6220001011537", "Electronics", 120, 70 },
                new object[] { "Phone Case", "جراب موبايل", "6220001011667", "Electronics", 90, 45 },
                new object[] { "AA Batteries (4)", "بطاريات AA (4)", "6220001011797", "Electronics", 60, 40 },
                new object[] { "Pasta 400 g", "مكرونة 400 جم", "6220001011926", "Groceries", 22, 17 },
                new object[] { "Cooking Oil 1 L", "زيت طعام 1 لتر", "6220001012053", "Groceries", 85, 70 },
                new object[] { "Lentils 1 kg", "عدس 1 كجم", "6220001012183", "Groceries", 60, 48 },
                new object[] { "Tomato Paste", "صلصة طماطم", "6220001012312", "Groceries", 18, 13 },
                new object[] { "Cheese 500 g", "جبنة 500 جم", "6220001012442", "Groceries", 95, 78 },
                new object[] { "Eggs (30)", "بيض (30)", "2004815162319", "Groceries", 165, 140 },
                new object[] { "Coffee 200 g", "بن 200 جم", "6220001012701", "Groceries", 140, 105 },
                new object[] { "Pencils (12)", "أقلام رصاص (12)", "6220001012831", "Stationery", 40, 24 },
                new object[] { "Stapler", "دباسة", "6220001012961", "Stationery", 75, 48 },
                new object[] { "Sticky Notes", "ورق لاصق", "6220001013098", "Stationery", 30, 18 },
                new object[] { "Laundry Detergent 3 kg", "مسحوق غسيل 3 كجم", "6220001013227", "Home", 210, 170 },
                new object[] { "Trash Bags (30)", "أكياس قمامة (30)", "6220001013357", "Home", 45, 30 },
                new object[] { "Kitchen Towels", "مناديل مطبخ", "6220001013487", "Home", 35, 26 },
                new object[] { "Mineral Water 1.5 L", "مياه معدنية 1.5 لتر", "6220001013616", "Beverages", 10, 7 },
                new object[] { "Cola 1 L", "كولا 1 لتر", "6220001013746", "Beverages", 25, 19 },
                new object[] { "Orange Juice 1 L", "عصير برتقال 1 لتر", "6220001013876", "Beverages", 45, 34 },
                new object[] { "Instant Coffee Sachets (10)", "قهوة سريعة (10 أكياس)", "6220001014002", "Beverages", 55, 40 },
                new object[] { "Shampoo 400 ml", "شامبو 400 مل", "6220001014132", "Personal Care", 95, 70 },
                new object[] { "Toothpaste", "معجون أسنان", "6220001014262", "Personal Care", 40, 28 },
                new object[] { "Soap Bar (3)", "صابون (3 قطع)", "6220001014392", "Personal Care", 35, 24 },
                new object[] { "Hand Sanitizer", "معقم يدين", "6220001014521", "Personal Care", 50, 32 },
                new object[] { "Potato Chips", "شيبسي", "6220001014651", "Snacks", 12, 9 },
                new object[] { "Chocolate Bar", "شوكولاتة", "6220001014781", "Snacks", 20, 14 },
                new object[] { "Biscuits", "بسكويت", "6220001014910", "Snacks", 10, 7 },
                new object[] { "Mixed Nuts 250 g", "مكسرات مشكلة 250 جم", "2002659031747", "Snacks", 120, 90 }
            };
            int i = 0;
            foreach (var x in list)
                NewProduct(t.AddMinutes(3 + i++ / 3.0), sara, (string)x[0], (string)x[1], (string)x[2], (string)x[3], Convert.ToDecimal(x[4]), Convert.ToDecimal(x[5]), 0, runsLow: (string)x[0] == "Coffee 200 g");

            foreach (var p in products.Where(p => p.NameEn == "Earphones" || p.NameEn == "Black Tea 250 g"))
                p.RunsLow = true;
        }

        static void NewCategory(DateTime t, Usr by, string en, string ar)
        {
            var c = new Cat { NameEn = en, NameAr = ar };
            Created(c, by, t);
            cats.Add(c);
            Log(t, Guid.NewGuid(), by, "Create", "/Categories/Create", "Category", c.Id, en, new List<Ch> { new Ch("NameEn", null, en), new Ch("NameAr", null, ar) });
        }

        static void NewProduct(DateTime t, Usr by, string en, string ar, string barcode, string category, decimal price, decimal cost, int stock, bool runsLow = false)
        {
            var cat = cats.Single(c => c.NameEn == category);
            var p = new Prod { NameEn = en, NameAr = ar, Barcode = barcode, Category = cat, Price = price, Cost = cost, Stock = stock, Weight = Demand(category) * (0.5 + R.NextDouble()), RunsLow = runsLow };
            Created(p, by, t);
            products.Add(p);
            Log(t, Guid.NewGuid(), by, "Create", "/Products/Create", "Product", p.Id, en, new List<Ch>
            {
                new Ch("NameEn", null, en), new Ch("NameAr", null, ar), new Ch("Barcode", null, barcode), new Ch("Category", null, category),
                new Ch("Price", null, price), new Ch("CostPrice", null, cost), new Ch("StockQuantity", null, stock)
            });
        }

        static void DeleteProduct(DateTime t, string name)
        {
            var p = products.Single(x => x.NameEn == name);
            p.IsDeleted = true;
            p.DeletedOn = AppTime.ToUtc(t);
            p.DeletedBy = sara.Id;
            Touched(p, sara, t);
            Log(t, Guid.NewGuid(), sara, "Delete", "/Products/Delete/" + p.Id, "Product", p.Id, p.NameEn);
        }

        // ---------- customers ----------

        static readonly string[] Men = { "Ahmed", "Mohamed", "Mahmoud", "Mostafa", "Hassan", "Ali", "Omar", "Khaled", "Tarek", "Amr", "Hany", "Sherif", "Wael", "Islam", "Ibrahim", "Youssef", "Mina", "Bassem", "Ayman", "Hossam" };
        static readonly string[] Women = { "Fatma", "Aya", "Nour", "Mariam", "Salma", "Heba", "Dina", "Rania", "Yasmin", "Esraa", "Mai", "Nada", "Shimaa", "Reem", "Marwa", "Hagar", "Doaa", "Habiba" };
        static readonly string[] Families = { "Hassan", "Ibrahim", "Abdelrahman", "Saeed", "Farouk", "Mansour", "Gamal", "Salah", "Nabil", "Fathy", "Ashraf", "Zaki", "Ragab", "Shawky", "Lotfy", "Hamdy", "Kamel", "Sobhy", "Naguib", "Abdallah" };
        static readonly string[] Places = { "Nasr City, Cairo", "Heliopolis, Cairo", "Maadi, Cairo", "Dokki, Giza", "Mohandessin, Giza", "6th of October", "Shubra, Cairo", "New Cairo", "Faisal, Giza", "Zamalek, Cairo", "Sheikh Zayed", "Haram, Giza" };

        static void NewCustomer(Usr by, DateTime t)
        {
            bool woman = R.NextDouble() < 0.45;
            string name = (woman ? Women[R.Next(Women.Length)] : Men[R.Next(Men.Length)]) + " " + Families[R.Next(Families.Length)];
            string phone;
            do phone = "01" + new[] { "0", "1", "2", "5" }[R.Next(4)] + R.Next(10000000, 99999999).ToString(Culture);
            while (!phones.Add(phone));

            var c = new Cust
            {
                FullName = name,
                Phone = phone,
                Email = R.NextDouble() < 0.3 ? name.Split(' ')[0].ToLowerInvariant() + "." + name.Split(' ')[1].ToLowerInvariant() + R.Next(10, 99) + "@mail.com" : null,
                Address = R.NextDouble() < 0.7 ? Places[R.Next(Places.Length)] : null,
                Weight = Math.Pow(R.NextDouble(), 3) * 10 + 0.2
            };
            Created(c, by, t);
            customers.Add(c);

            var ch = new List<Ch> { new Ch("FullName", null, c.FullName), new Ch("Phone", null, c.Phone) };
            if (c.Email != null) ch.Add(new Ch("Email", null, c.Email));
            if (c.Address != null) ch.Add(new Ch("Address", null, c.Address));
            Log(t, Guid.NewGuid(), by, "Create", "/Customers/Create", "Customer", c.Id, c.FullName, ch);
        }

        static void EditCustomer(DateTime t)
        {
            var c = customers.Where(x => !x.IsDeleted && !x.WalkIn).OrderBy(x => R.Next()).First();
            string address = Places[R.Next(Places.Length)];
            Log(t, Guid.NewGuid(), sara, "Update", "/Customers/Edit/" + c.Id, "Customer", c.Id, c.FullName, new List<Ch> { new Ch("Address", c.Address, address) });
            c.Address = address;
            Touched(c, sara, t);
        }

        static void DeleteCustomer(DateTime t)
        {
            var c = customers.Where(x => !x.IsDeleted && !x.WalkIn && !x.Seeded).OrderBy(x => x.Weight).First();
            c.IsDeleted = true;
            c.DeletedOn = AppTime.ToUtc(t);
            c.DeletedBy = sara.Id;
            Touched(c, sara, t);
            Log(t, Guid.NewGuid(), sara, "Delete", "/Customers/Delete/" + c.Id, "Customer", c.Id, c.FullName);
        }

        // ---------- staff, roles and settings ----------

        static Usr NewUser(DateTime t, string username, string name, Role role, string ip, string agent)
        {
            var u = new Usr { Username = username, FullName = name, Email = username + "@dukkan.local", Hash = hash, Role = role, Ip = ip, Agent = agent };
            Created(u, admin, t);
            users.Add(u);
            Log(t, Guid.NewGuid(), admin, "Create", "/Users/Create", "User", u.Id, username, new List<Ch>
            {
                new Ch("Username", null, username), new Ch("Password", null, Hidden), new Ch("FullName", null, name),
                new Ch("Email", null, u.Email), new Ch("IsActive", null, true), new Ch("Role", null, role.NameEn)
            });
            Active(admin, t);
            return u;
        }

        static void Deactivate(DateTime t, Usr u)
        {
            u.IsActive = false;
            Touched(u, admin, t);
            Log(t, Guid.NewGuid(), admin, "Deactivate", "/Users/ToggleActive/" + u.Id, "User", u.Id, u.Username, new List<Ch> { new Ch("IsActive", true, false) });
            Active(admin, t);
        }

        static void CreateSeniorRole(DateTime t)
        {
            var req = Guid.NewGuid();
            senior = new Role { NameEn = "Senior Cashier", NameAr = "كاشير أول", Description = "Cashier who can also cancel invoices and manage customers." };
            Created(senior, admin, t);
            roles.Add(senior);
            Log(t, req, admin, "Create", "/Roles/Create", "Role", senior.Id, senior.NameEn, new List<Ch>
            {
                new Ch("NameEn", null, senior.NameEn), new Ch("NameAr", null, senior.NameAr), new Ch("Description", null, senior.Description), new Ch("IsSystem", null, false)
            });
            foreach (var key in new[] { "pos.use", "invoices.create", "invoices.view", "invoices.cancel", "customers.view", "customers.manage" })
            {
                var p = new Perm { Role = senior, Key = key };
                Created(p, admin, t);
                perms.Add(p);
                Log(t, req, admin, "Create", "/Roles/Create", "RolePermission", p.Id, senior.NameEn + " · " + key, new List<Ch> { new Ch("Permission", null, key) }, "Role", senior.Id);
            }

            var at = t.AddMinutes(5);
            Log(at, Guid.NewGuid(), admin, "Update", "/Users/Edit/" + mona.Id, "User", mona.Id, mona.Username, new List<Ch> { new Ch("Role", cashier.NameEn, senior.NameEn) });
            mona.Role = senior;
            Touched(mona, admin, at);
            Active(admin, at);
        }

        static void ChangeSetting(DateTime t, string key, string value)
        {
            var s = settings.Single(x => x.Key == key);
            Log(t, Guid.NewGuid(), admin, "Update", "/Settings", "AppSetting", s.Id, key, new List<Ch> { new Ch("Value", s.Value, value) });
            s.Value = value;
            Touched(s, admin, t);
            Active(admin, t);
        }

        // ---------- sign-ins ----------

        static void Sessions(DateTime day)
        {
            foreach (var pair in active)
            {
                var times = pair.Value.OrderBy(x => x).ToList();
                int first = 0;
                for (int i = 1; i <= times.Count; i++)
                    if (i == times.Count || (times[i] - times[i - 1]).TotalHours > 4)
                    {
                        Session(pair.Key, times[first], times[i - 1]);
                        first = i;
                    }
            }
        }

        static void Session(Usr u, DateTime from, DateTime to)
        {
            var login = from.AddMinutes(-R.Next(2, 20));

            if (R.NextDouble() < 0.03)
                Log(login.AddSeconds(-40), Guid.NewGuid(), null, "LoginFailed", "/Auth/Login", userName: u.Username, userId: u.Id, ip: u.Ip, agent: u.Agent);
            if (u.Role != administrator && R.NextDouble() < 0.015)
            {
                Log(login.AddSeconds(-20), Guid.NewGuid(), u, "LoginBlocked", "/Auth/Login", label: "Already signed in elsewhere");
                var req = Guid.NewGuid();
                Log(login, req, u, "SessionTakeOver", "/Auth/Login", label: "Ended the session signed in elsewhere");
                Log(login, req, u, "Login", "/Auth/Login");
            }
            else
                Log(login, Guid.NewGuid(), u, "Login", "/Auth/Login");

            var logout = to.AddMinutes(R.Next(2, 15));
            if (logout < now && R.NextDouble() < 0.85)
                Log(logout, Guid.NewGuid(), u, "Logout", "/Auth/Logout");
        }

        static void Event(DateTime t, Usr u, string action, string label, string url = null, string ip = null, string agent = null)
        {
            Log(t, Guid.NewGuid(), u, action, url ?? "/" + label, label: label, ip: ip, agent: agent);
        }

        // ---------- cashier shifts ----------
        // Worked out from the finished sales, and from their numbers instead of R: the rest of the year stays the same.

        static void Shifts()
        {
            var made = audit.Where(a => a.EntityType == "Invoice" && a.Action == "Create").ToDictionary(a => a.EntityId.Value);

            foreach (var inv in invoices)
            {
                // the larger the sale, the more often it is paid by card
                inv.Payment = Roll(inv.Number, 100) < (inv.Total >= 500 ? 55 : inv.Total >= 150 ? 32 : 12) ? PaymentMethod.Card : PaymentMethod.Cash;
                if (made[inv.Id].Url == "/Pos/Checkout")
                    inv.Paid = inv.Payment == PaymentMethod.Card ? inv.Total : Handed(inv);
            }

            // one drawer for each person and day
            foreach (var day in invoices.GroupBy(i => i.Date.Date).OrderBy(g => g.Key))
            {
                var today = new List<Drawer>();
                foreach (var mine in day.GroupBy(i => i.CreatedBy))
                {
                    var u = users.Single(x => x.Id == mine.Key);
                    var times = mine.Select(i => i.Date).ToList();
                    if (u.Username == "mona")   // she gives the money of a cancelled invoice back from her own drawer
                        times.AddRange(audit.Where(a => a.Action == "Cancel" && a.UserId == u.Id).Select(a => AppTime.ToLocal(a.OccurredOn)).Where(t => t.Date == day.Key));

                    var d = new Drawer { User = u, From = times.Min().AddSeconds(-60), To = times.Max().AddSeconds(90), Opening = u.Role == cashier || u.Role == senior ? 500 : 300 };
                    var desk = day.Key.AddHours(day.Key.DayOfWeek == DayOfWeek.Saturday ? 9 : 11).AddMinutes(12);
                    if (u.Username == "sara" && d.From > desk) d.From = desk;   // she counts her drawer when she arrives
                    d.Cash = d.Opening;
                    today.Add(d);
                    foreach (var inv in mine) inv.Shift = d;
                }

                int n = 0;
                foreach (var d in today.OrderBy(x => x.From))
                {
                    d.Number = "SH-" + day.Key.ToString("yyyyMMdd", Culture) + "-" + (++n).ToString("D4");
                    d.CreatedOn = AppTime.ToUtc(d.From);
                    d.CreatedBy = d.User.Id;
                    drawers.Add(d);
                    Log(d.From, Guid.NewGuid(), d.User, "Create", "/Shifts/Open", "Shift", d.Id, d.Number, new List<Ch>
                    {
                        new Ch("ShiftNumber", null, d.Number), new Ch("User", null, d.User.Username), new Ch("OpeningCash", null, d.Opening)
                    });
                }
            }

            foreach (var inv in invoices)
            {
                var row = made[inv.Id];
                var changes = JArray.Parse(row.Changes);
                var more = new List<Ch> { new Ch("PaymentMethod", null, inv.Payment), new Ch("Shift", null, inv.Shift.Number) };
                if (inv.Paid.HasValue) more.Insert(0, new Ch("AmountPaid", null, inv.Paid));
                var status = changes.Single(x => (string)x["field"] == "Status");
                foreach (var change in more) status.AddBeforeSelf(JObject.FromObject(change));
                row.Changes = changes.ToString(Formatting.None);
            }

            Cash();
            foreach (var d in drawers) CloseDrawer(d);
        }

        // everything that enters and leaves the drawers, in order
        static void Cash()
        {
            var events = invoices.Where(i => i.Payment == PaymentMethod.Cash).Select(i => Tuple.Create(i.Date, i, (Audit)null))
                .Concat(audit.Where(a => a.EntityType == "Invoice" && a.Action == "Cancel").Select(a => Tuple.Create(AppTime.ToLocal(a.OccurredOn), invoices.Single(i => i.Id == a.EntityId), a)))
                .OrderBy(e => e.Item1).ToList();

            foreach (var e in events)
            {
                var t = e.Item1;
                var inv = e.Item2;
                if (e.Item3 != null)
                {
                    // from an open drawer with enough in it, one's own first, or the safe; a senior cashier only has their own
                    if (inv.Payment == PaymentMethod.Card) continue;
                    var by = users.Single(x => x.Id == e.Item3.UserId);
                    var from = drawers.Where(d => d.From <= t && t < d.To && (by.Role == senior ? d.User == by : d.Cash >= inv.Total)).OrderByDescending(d => d.User == by).FirstOrDefault();
                    if (from != null) AddMove(from, t, by, CashMovement.Refund, inv.Total, null, inv, e.Item3);
                    continue;
                }

                var s = inv.Shift;
                s.Cash += inv.Total;
                var next = t.AddSeconds(30);
                if (s.Cash > 2500)
                    AddMove(s, next, s.User, CashMovement.Out, Math.Floor((s.Cash - 500) / 100) * 100, "Handed to the safe");
                else
                    switch (Roll("move " + inv.Number, 130))
                    {
                        case 0: AddMove(s, next, s.User, CashMovement.Out, 40, "Tea and sugar"); break;
                        case 1: AddMove(s, next, s.User, CashMovement.Out, 85, "Cleaning supplies"); break;
                        case 2: AddMove(s, next, s.User, CashMovement.Out, 60, "Paper rolls for the receipt printer"); break;
                        case 3: AddMove(s, next, s.User, CashMovement.In, 200, "Small change from the safe"); break;
                    }
            }
        }

        static void AddMove(Drawer d, DateTime t, Usr by, string type, decimal amount, string reason, Inv inv = null, Audit cancel = null)
        {
            var m = new Move { Shift = d, Type = type, Amount = amount, Reason = reason, Invoice = inv, CreatedOn = AppTime.ToUtc(t), CreatedBy = by.Id };
            moves.Add(m);
            d.Cash += type == CashMovement.In ? amount : -amount;

            var changes = new List<Ch> { new Ch("Type", null, type), new Ch("Amount", null, amount) };
            if (reason != null) changes.Add(new Ch("Reason", null, reason));
            Log(t, cancel != null ? cancel.RequestId : Guid.NewGuid(), by, "Create", cancel != null ? cancel.Url : "/Shifts/Move", "CashMovement", m.Id,
                d.Number + " · " + (inv != null ? inv.Number : reason), changes, "Shift", d.Id);
        }

        static void CloseDrawer(Drawer d)
        {
            var sara = users.Single(u => u.Username == "sara");
            var morning = d.From.Date.AddDays(1).AddHours(d.From.DayOfWeek == DayOfWeek.Friday ? 9 : 11).AddMinutes(35);
            bool saraNext = d.From.DayOfWeek != DayOfWeek.Thursday && morning < now;   // she is off on Fridays
            int roll = Roll("count " + d.Number, 1000);

            // a few are forgotten at night, and closed by the manager in the morning
            bool forgotten = roll < 6 && saraNext && d.User != sara && d.From.Hour >= 15;
            if (!forgotten && d.To > now) return;   // still at work

            decimal difference = 0;
            string note = null;
            if (forgotten) note = "Left open last night, counted it in the morning";
            else if (d.User.Username == "admin") { }
            else if (roll < 16) { difference = -50; note = "Gave the change of a 200 note twice, I think"; }
            else if (roll < 26) { difference = -100; note = "Counted it three times"; }
            else if (roll < 150) difference = -(1 + Roll("short " + d.Number, 20));
            else if (roll < 230) difference = 1 + Roll("over " + d.Number, 15);

            var by = forgotten ? sara : d.User;
            var t = forgotten ? morning : d.To;
            d.Expected = d.Cash;
            decimal counted = Math.Max(0, d.Cash + difference);
            bool mistyped = !forgotten && saraNext && d.User != sara && roll >= 994;
            d.Counted = mistyped ? counted + 900 : counted;
            d.Note = note;
            d.ClosedOn = AppTime.ToUtc(t);
            d.ClosedBy = by.Id;
            d.ModifiedOn = d.ClosedOn;
            d.ModifiedBy = by.Id;

            var changes = new List<Ch> { new Ch("ClosedOn", null, d.ClosedOn), new Ch("ExpectedCash", null, d.Expected), new Ch("CountedCash", null, d.Counted) };
            if (note != null) changes.Add(new Ch("ClosingNote", null, note));
            Log(t, Guid.NewGuid(), by, "Close", "/Shifts/Close/" + d.Id, "Shift", d.Id, d.Number, changes);

            if (!mistyped) return;
            var later = morning.AddMinutes(10);
            d.Correction = "Typed 900 too much, we counted it again together";
            Log(later, Guid.NewGuid(), sara, "Update", "/Shifts/Correct/" + d.Id, "Shift", d.Id, d.Number, new List<Ch> { new Ch("CountedCash", d.Counted, counted), new Ch("CorrectionNote", null, d.Correction) });
            d.Counted = counted;
            d.ModifiedOn = AppTime.ToUtc(later);
            d.ModifiedBy = sara.Id;
        }

        // the notes a customer hands over: often exact, otherwise the next 10, 50, 100 or 200
        static decimal Handed(Inv inv)
        {
            int note = new[] { 0, 0, 10, 50, 100, 200 }[Roll("paid " + inv.Number, 6)];
            return note == 0 ? inv.Total : Math.Ceiling(inv.Total / note) * note;
        }

        // the same number below "sides" for the same text, every time
        static int Roll(string text, int sides)
        {
            uint hash = 2166136261;
            foreach (char ch in text) hash = (hash ^ ch) * 16777619;
            hash ^= hash >> 15;
            hash *= 2246822519;
            return (int)((hash ^ (hash >> 13)) % (uint)sides);
        }

        // ---------- helpers ----------

        static void Created(E e, Usr by, DateTime t)
        {
            e.CreatedOn = AppTime.ToUtc(t);
            e.CreatedBy = by.Id;
            Active(by, t);
        }

        static void Touched(E e, Usr by, DateTime t)
        {
            e.ModifiedOn = AppTime.ToUtc(t);
            e.ModifiedBy = by.Id;
            Active(by, t);
        }

        static void Active(Usr u, DateTime t)
        {
            if (!active.ContainsKey(u)) active[u] = new List<DateTime>();
            active[u].Add(t);
        }

        static void Log(DateTime t, Guid req, Usr u, string action, string url, string type = null, Guid? id = null, string label = null, List<Ch> changes = null,
                        string parentType = null, Guid? parentId = null, string userName = null, Guid? userId = null, string ip = null, string agent = null)
        {
            audit.Add(new Audit
            {
                OccurredOn = AppTime.ToUtc(t),
                RequestId = req,
                UserId = u != null ? u.Id : userId,
                UserName = u != null ? u.Username : userName,
                Action = action,
                EntityType = type,
                EntityId = id,
                ParentType = parentType,
                ParentId = parentId,
                Label = label,
                Changes = changes == null || changes.Count == 0 ? null : JsonConvert.SerializeObject(changes),
                Ip = ip ?? (u != null ? u.Ip : null),
                Browser = agent ?? (u != null ? u.Agent : null),
                Url = url
            });
        }

        public static string Text(object v)
        {
            if (v == null) return null;
            if (v is decimal) return ((decimal)v).ToString("0.00", Culture);
            if (v is DateTime) return ((DateTime)v).ToString("yyyy-MM-dd HH:mm:ss", Culture);
            return Convert.ToString(v, Culture);
        }

        static int Pick(int[] weights)
        {
            int roll = R.Next(weights.Sum());
            for (int i = 0; i < weights.Length; i++)
            {
                if (roll < weights[i]) return i;
                roll -= weights[i];
            }
            return weights.Length - 1;
        }

        static T Weighted<T>(List<T> items, Func<T, double> weight) where T : class
        {
            if (items.Count == 0) return null;
            double roll = R.NextDouble() * items.Sum(weight);
            foreach (var x in items)
            {
                roll -= weight(x);
                if (roll <= 0) return x;
            }
            return items[items.Count - 1];
        }

        static void Report()
        {
            Console.WriteLine("Invoices: " + invoices.Count + " (" + invoices.Count(i => i.Status == "Cancelled") + " cancelled), lines: " + invoices.Sum(i => i.Lines.Count));
            Console.WriteLine("Revenue: " + invoices.Where(i => i.Status == "Confirmed").Sum(i => i.Total).ToString("N2", Culture));
            var closed = drawers.Where(d => d.Counted.HasValue).ToList();
            Console.WriteLine("Shifts: " + drawers.Count + " (" + closed.Count(d => d.Counted < d.Expected) + " short, " + closed.Count(d => d.Counted > d.Expected) + " over, "
                + closed.Count(d => d.ClosedBy != d.User.Id) + " closed by the manager, " + closed.Count(d => d.Correction != null) + " corrected), cash movements: " + string.Join(", ", moves.GroupBy(m => m.Type).Select(g => g.Key + " " + g.Count()))
                + ", paid by card: " + invoices.Count(i => i.Payment == PaymentMethod.Card));
            Console.WriteLine("Customers: " + customers.Count + ", products: " + products.Count + ", users: " + users.Count + ", audit rows: " + audit.Count);
            Console.WriteLine("Low stock now (<=10): " + string.Join(", ", products.Where(p => !p.IsDeleted && p.Stock <= 10).Select(p => p.NameEn + " " + p.Stock)));
            foreach (var g in audit.GroupBy(a => a.Action).OrderByDescending(g => g.Count()))
                Console.WriteLine("  " + g.Key + ": " + g.Count());
        }

        // ---------- writing ----------

        static void Save(SqlConnection c, SqlTransaction tx)
        {
            // the seed ran today; it now looks as if the shop opened at the start of the year
            var opened = AppTime.ToUtc(Start.AddHours(7));
            foreach (var table in new[] { "Roles", "RolePermissions", "Users", "Categories", "Products", "Customers", "AppSettings" })
                Exec(c, tx, "UPDATE " + table + " SET CreatedOn = @p0 WHERE CreatedBy = @p1", opened, SystemId);
            Exec(c, tx, "UPDATE AuditLogs SET OccurredOn = @p0 WHERE UserName = 'System'", opened);

            string[] s = E.StampColumns;
            Bulk(c, tx, "Categories", new[] { "Id", "NameEn", "NameAr" }.Concat(s), cats.Where(x => !x.Seeded).Select(x => x.With(x.Id, x.NameEn, x.NameAr)));
            Bulk(c, tx, "Products", new[] { "Id", "NameEn", "NameAr", "Barcode", "CategoryId", "Price", "CostPrice", "StockQuantity" }.Concat(s),
                products.Where(x => !x.Seeded).Select(x => x.With(x.Id, x.NameEn, x.NameAr, x.Barcode, x.Category.Id, x.Price, x.Cost, x.Stock)));
            Bulk(c, tx, "Customers", new[] { "Id", "FullName", "Phone", "Email", "Address" }.Concat(s),
                customers.Where(x => !x.Seeded).Select(x => x.With(x.Id, x.FullName, x.Phone, x.Email, x.Address)));
            Bulk(c, tx, "Roles", new[] { "Id", "NameEn", "NameAr", "Description", "IsSystem" }.Concat(s), roles.Where(x => !x.Seeded).Select(x => x.With(x.Id, x.NameEn, x.NameAr, x.Description, x.IsSystem)));
            Bulk(c, tx, "RolePermissions", new[] { "Id", "RoleId", "Permission" }.Concat(s), perms.Select(x => x.With(x.Id, x.Role.Id, x.Key)));
            Bulk(c, tx, "Users", new[] { "Id", "Username", "PasswordEncrypted", "FullName", "Email", "IsActive", "RoleId" }.Concat(s),
                users.Where(x => !x.Seeded).Select(x => x.With(x.Id, x.Username, x.Hash, x.FullName, x.Email, x.IsActive, x.Role.Id)));
            SaveShifts(c, tx);
            Bulk(c, tx, "Invoices", new[] { "Id", "InvoiceNumber", "CustomerId", "InvoiceDate", "SubTotal", "InvoiceDiscountPct", "InvoiceDiscountAmt", "TotalAmount", "AmountPaid", "PaymentMethod", "ShiftId", "Notes", "Status" }.Concat(s),
                invoices.Select(x => x.With(x.Id, x.Number, x.Customer.Id, x.Date, x.Sub, x.Pct, x.Amt, x.Total, x.Paid, x.Payment, x.Shift.Id, null, x.Status)));
            SaveMoves(c, tx);
            Bulk(c, tx, "InvoiceItems", new[] { "Id", "InvoiceId", "ProductId", "ProductName", "UnitPrice", "UnitCost", "Quantity", "DiscountPct", "DiscountAmt", "LineTotal" }.Concat(s),
                invoices.SelectMany(i => i.Lines.Select(x => x.With(x.Id, i.Id, x.Product.Id, x.Product.NameEn, x.Price, x.Cost, x.Qty, x.Pct, x.Amt, x.Total))));
            Bulk(c, tx, "AuditLogs", new[] { "Id", "OccurredOn", "RequestId", "UserId", "UserName", "Action", "EntityType", "EntityId", "ParentType", "ParentId", "Label", "Changes", "IpAddress", "Browser", "Url" },
                audit.Select(a => new object[] { a.Id, a.OccurredOn, a.RequestId, a.UserId, a.UserName, a.Action, a.EntityType, a.EntityId, a.ParentType, a.ParentId, a.Label, a.Changes, a.Ip, a.Browser, a.Url }.Select(E.N).ToArray()));

            // what happened since to the seeded rows
            foreach (var p in products.Where(x => x.Seeded))
                Exec(c, tx, "UPDATE Products SET Price = @p1, CostPrice = @p2, StockQuantity = @p3, ModifiedOn = @p4, ModifiedBy = @p5, IsDeleted = @p6, DeletedOn = @p7, DeletedBy = @p8 WHERE Id = @p0",
                    p.Id, p.Price, p.Cost, p.Stock, p.ModifiedOn, p.ModifiedBy, p.IsDeleted, p.DeletedOn, p.DeletedBy);
            foreach (var x in customers.Where(x => x.Seeded))
                Exec(c, tx, "UPDATE Customers SET Address = @p1, ModifiedOn = @p2, ModifiedBy = @p3, IsDeleted = @p4, DeletedOn = @p5, DeletedBy = @p6 WHERE Id = @p0",
                    x.Id, x.Address, x.ModifiedOn, x.ModifiedBy, x.IsDeleted, x.DeletedOn, x.DeletedBy);
            foreach (var x in settings.Where(x => x.ModifiedOn.HasValue))
                Exec(c, tx, "UPDATE AppSettings SET Value = @p1, ModifiedOn = @p2, ModifiedBy = @p3 WHERE Id = @p0", x.Id, x.Value, x.ModifiedOn, x.ModifiedBy);
        }

        static void SaveShifts(SqlConnection c, SqlTransaction tx)
        {
            Bulk(c, tx, "Shifts", new[] { "Id", "ShiftNumber", "UserId", "OpeningCash", "ClosedOn", "ClosedBy", "ExpectedCash", "CountedCash", "ClosingNote", "CorrectionNote" }.Concat(E.StampColumns),
                drawers.Select(x => x.With(x.Id, x.Number, x.User.Id, x.Opening, x.ClosedOn, x.ClosedBy, x.Expected, x.Counted, x.Note, x.Correction)));
        }

        static void SaveMoves(SqlConnection c, SqlTransaction tx)
        {
            Bulk(c, tx, "CashMovements", new[] { "Id", "ShiftId", "Type", "Amount", "Reason", "InvoiceId" }.Concat(E.StampColumns),
                moves.Select(x => x.With(x.Id, x.Shift.Id, x.Type, x.Amount, x.Reason, x.Invoice?.Id)));
        }

        static void Bulk(SqlConnection c, SqlTransaction tx, string table, IEnumerable<string> columns, IEnumerable<object[]> rows)
        {
            var cols = columns.ToArray();
            var dt = new DataTable();
            foreach (var col in cols) dt.Columns.Add(col, typeof(object));
            foreach (var r in rows) dt.Rows.Add(r);

            using (var b = new SqlBulkCopy(c, SqlBulkCopyOptions.CheckConstraints, tx) { DestinationTableName = "dbo." + table, BulkCopyTimeout = 600 })
            {
                foreach (var col in cols) b.ColumnMappings.Add(col, col);
                b.WriteToServer(dt);
            }
            Console.WriteLine("  " + table + ": " + dt.Rows.Count);
        }

        static void Exec(SqlConnection c, SqlTransaction tx, string sql, params object[] values)
        {
            using (var cmd = new SqlCommand(sql, c, tx))
            {
                for (int i = 0; i < values.Length; i++)
                    cmd.Parameters.AddWithValue("@p" + i, E.N(values[i]));
                cmd.ExecuteNonQuery();
            }
        }

        static object Scalar(SqlConnection c, SqlTransaction tx, string sql)
        {
            using (var cmd = new SqlCommand(sql, c, tx)) return cmd.ExecuteScalar();
        }

        static void Read(SqlConnection c, string sql, Action<SqlDataReader> row)
        {
            using (var cmd = new SqlCommand(sql, c))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) row(r);
        }
    }
}
