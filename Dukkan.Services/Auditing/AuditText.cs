using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Dukkan.Data.Auditing;
using Dukkan.Data.Entities;
using Dukkan.Data.Helpers;
using Dukkan.Data.Security;
using Dukkan.Services.Helpers;

namespace Dukkan.Services.Auditing
{
    /// <summary>One changed field of an audit row, as stored (the values are text).</summary>
    public class AuditChange
    {
        [JsonProperty("field")]
        public string Field { get; set; }

        [JsonProperty("old")]
        public string Old { get; set; }

        [JsonProperty("new")]
        public string New { get; set; }
    }

    /// <summary>
    /// How audit rows read to people: actions, record types, fields and values in the user's language.
    /// Rows are stored in English keys, so the log reads the same in both languages.
    /// </summary>
    public static class AuditText
    {
        /// <summary>Filter values that stand for a group of actions.</summary>
        public const string AllChanges = "@changes", AllSecurity = "@security", AllOutput = "@output";

        public static readonly string[] ChangeActions =
        {
            AuditActions.Create, AuditActions.Update, AuditActions.Delete, AuditActions.Restore,
            AuditActions.Cancel, AuditActions.Activate, AuditActions.Deactivate, AuditActions.Close
        };

        public static readonly string[] SecurityActions =
        {
            AuditActions.Login, AuditActions.Logout, AuditActions.LoginFailed, AuditActions.LoginBlocked,
            AuditActions.SessionTakeOver, AuditActions.AccessDenied, AuditActions.Cleanup
        };

        public static readonly string[] OutputActions = { AuditActions.ExportExcel, AuditActions.ExportPdf, AuditActions.Print };

        /// <summary>The warning signs among the security events.</summary>
        public static readonly string[] WarningActions = { AuditActions.LoginFailed, AuditActions.LoginBlocked, AuditActions.AccessDenied };

        /// <summary>Record types with a history page (invoice lines, role permissions and cash movements belong to their invoice / role / shift).</summary>
        public static readonly string[] RecordTypes = { "Invoice", "Shift", "Product", "Category", "Customer", "User", "Role", "AppSetting" };

        /// <summary>The actions a filter value stands for: one action, a group, or null for every action.</summary>
        public static string[] Actions(string kind)
        {
            switch (kind)
            {
                case AllChanges: return ChangeActions;
                case AllSecurity: return SecurityActions;
                case AllOutput: return OutputActions;
            }

            return ActionInfo.ContainsKey(kind ?? "") ? new[] { kind } : null;
        }

        public static string GroupName(string kind)
        {
            switch (kind)
            {
                case AllChanges: return T("All changes", "كل التغييرات");
                case AllSecurity: return T("Sign-in & security", "الدخول والأمان");
                case AllOutput: return T("Exports & printing", "التصدير والطباعة");
                default: return ActionName(kind);
            }
        }

        // ---------- actions ----------

        // English, Arabic, icon, tone
        private static readonly Dictionary<string, string[]> ActionInfo = new Dictionary<string, string[]>
        {
            { AuditActions.Create, new[] { "Created", "إنشاء", "plus-circle", "ok" } },
            { AuditActions.Update, new[] { "Changed", "تعديل", "pencil-simple-line", "info" } },
            { AuditActions.Delete, new[] { "Deleted", "حذف", "trash", "bad" } },
            { AuditActions.Restore, new[] { "Restored", "استعادة", "arrow-counter-clockwise", "ok" } },
            { AuditActions.Cancel, new[] { "Cancelled", "إلغاء", "x-circle", "bad" } },
            { AuditActions.Activate, new[] { "Activated", "تفعيل", "toggle-right", "ok" } },
            { AuditActions.Deactivate, new[] { "Deactivated", "إيقاف", "toggle-left", "bad" } },
            { AuditActions.Close, new[] { "Closed", "إغلاق", "lock-key", "info" } },
            { AuditActions.Login, new[] { "Signed in", "تسجيل دخول", "sign-in", "muted" } },
            { AuditActions.Logout, new[] { "Signed out", "تسجيل خروج", "sign-out", "muted" } },
            { AuditActions.LoginFailed, new[] { "Failed sign-in", "محاولة دخول فاشلة", "warning-circle", "warn" } },
            { AuditActions.LoginBlocked, new[] { "Blocked sign-in", "منع تسجيل الدخول", "prohibit", "warn" } },
            { AuditActions.SessionTakeOver, new[] { "Took over a session", "إنهاء جلسة أخرى", "swap", "warn" } },
            { AuditActions.AccessDenied, new[] { "Access denied", "رفض الوصول", "lock-key", "bad" } },
            { AuditActions.ExportExcel, new[] { "Exported Excel", "تصدير Excel", "file-xls", "sign" } },
            { AuditActions.ExportPdf, new[] { "Exported PDF", "تصدير PDF", "file-pdf", "sign" } },
            { AuditActions.Print, new[] { "Printed", "طباعة", "printer", "sign" } },
            { AuditActions.Cleanup, new[] { "Deleted old activity", "حذف النشاط القديم", "broom", "warn" } }
        };

        public static string ActionName(string action)
        {
            string[] info;
            return ActionInfo.TryGetValue(action ?? "", out info) ? T(info[0], info[1]) : action;
        }

        public static string ActionIcon(string action)
        {
            string[] info;
            return ActionInfo.TryGetValue(action ?? "", out info) ? info[2] : "circle";
        }

        /// <summary>ok, info, bad, warn, muted or sign (the colour of the action's icon).</summary>
        public static string Tone(string action)
        {
            string[] info;
            return ActionInfo.TryGetValue(action ?? "", out info) ? info[3] : "muted";
        }

        public static string BadgeClass(string action)
        {
            switch (Tone(action))
            {
                case "ok": return "badge-success";
                case "info": return "badge-info";
                case "bad": return "badge-danger";
                case "warn": return "badge-warning";
                case "sign": return "badge-dark";
                default: return "badge-inactive";
            }
        }

        /// <summary>True for actions whose changed fields say what happened (shown inline).</summary>
        public static bool ShowsChanges(string action)
        {
            return action == AuditActions.Update || action == AuditActions.Cancel ||
                   action == AuditActions.Activate || action == AuditActions.Deactivate || action == AuditActions.Close;
        }

        // ---------- record types ----------

        // English, Arabic, icon
        private static readonly Dictionary<string, string[]> TypeInfo = new Dictionary<string, string[]>
        {
            { "Invoice", new[] { "Invoice", "فاتورة", "receipt" } },
            { "InvoiceItem", new[] { "Invoice line", "سطر فاتورة", "list" } },
            { "Shift", new[] { "Shift", "وردية", "clock-user" } },
            { "CashMovement", new[] { "Cash movement", "حركة نقدية", "hand-coins" } },
            { "Product", new[] { "Product", "منتج", "package" } },
            { "Category", new[] { "Category", "فئة", "tag" } },
            { "Customer", new[] { "Customer", "عميل", "user" } },
            { "User", new[] { "User account", "حساب مستخدم", "identification-badge" } },
            { "Role", new[] { "Role", "دور", "shield-check" } },
            { "RolePermission", new[] { "Role permission", "صلاحية دور", "shield-check" } },
            { "AppSetting", new[] { "Setting", "إعداد", "gear-six" } }
        };

        public static string TypeName(string type)
        {
            if (string.IsNullOrEmpty(type)) return "";
            string[] info;
            return TypeInfo.TryGetValue(type, out info) ? T(info[0], info[1]) : type;
        }

        public static string TypeIcon(string type)
        {
            string[] info;
            return TypeInfo.TryGetValue(type ?? "", out info) ? info[2] : "file";
        }

        /// <summary>The record's name as shown: settings and permissions by their readable names.</summary>
        public static string Label(string type, string label)
        {
            if (string.IsNullOrEmpty(label)) return label;

            if (type == "AppSetting")
                return Setting(label);

            if (type == "RolePermission")
            {
                int dot = label.LastIndexOf(" · ", StringComparison.Ordinal);
                if (dot > 0)
                    return label.Substring(0, dot) + " · " + PermissionName(label.Substring(dot + 3));
            }

            return label;
        }

        public static string Setting(string key)
        {
            switch (key)
            {
                case "LowStockThreshold": return T("Low-stock level", "حد المخزون المنخفض");
                case "RequireShift": return T("Selling needs an open shift", "البيع يتطلب وردية مفتوحة");
                case "ShopOpensAt": return T("Shop opens at", "ساعة الفتح");
                case "ActivityMonths": return T("Delete activity older than (months, 0 = never)", "حذف سجل النشاط الأقدم من (بالأشهر، 0 = أبداً)");
                case "ShopClosesAt": return T("Shop closes at", "ساعة الإغلاق");
                case "ShowLowStockAlerts": return T("Low-stock alerts on the dashboard", "تنبيهات المخزون المنخفض في الرئيسية");
                default: return key;
            }
        }

        public static string PermissionName(string key)
        {
            var permission = Permissions.All.FirstOrDefault(p => p.Key == key);
            return permission == null ? key : T(permission.NameEn, permission.NameAr);
        }

        // ---------- fields and values ----------

        private static readonly Dictionary<string, string[]> FieldInfo = new Dictionary<string, string[]>
        {
            { "NameEn", new[] { "Name (English)", "الاسم (إنجليزي)" } },
            { "NameAr", new[] { "Name (Arabic)", "الاسم (عربي)" } },
            { "Description", new[] { "Description", "الوصف" } },
            { "Barcode", new[] { "Barcode", "الباركود" } },
            { "Price", new[] { "Price", "السعر" } },
            { "CostPrice", new[] { "Cost price", "سعر التكلفة" } },
            { "StockQuantity", new[] { "Stock", "المخزون" } },
            { "Category", new[] { "Category", "الفئة" } },
            { "FullName", new[] { "Full name", "الاسم الكامل" } },
            { "Phone", new[] { "Phone", "الهاتف" } },
            { "Email", new[] { "Email", "البريد الإلكتروني" } },
            { "Address", new[] { "Address", "العنوان" } },
            { "Username", new[] { "Username", "اسم المستخدم" } },
            { "Password", new[] { "Password", "كلمة المرور" } },
            { "IsActive", new[] { "Active", "نشط" } },
            { "Role", new[] { "Role", "الدور" } },
            { "IsSystem", new[] { "System role", "دور النظام" } },
            { "Permission", new[] { "Permission", "الصلاحية" } },
            { "InvoiceNumber", new[] { "Invoice number", "رقم الفاتورة" } },
            { "Customer", new[] { "Customer", "العميل" } },
            { "InvoiceDate", new[] { "Date", "التاريخ" } },
            { "SubTotal", new[] { "Subtotal", "المجموع الفرعي" } },
            { "InvoiceDiscountPct", new[] { "Invoice discount %", "خصم الفاتورة %" } },
            { "InvoiceDiscountAmt", new[] { "Invoice discount", "خصم الفاتورة" } },
            { "TotalAmount", new[] { "Total", "الإجمالي" } },
            { "AmountPaid", new[] { "Paid", "المدفوع" } },
            { "PaymentMethod", new[] { "Payment", "الدفع" } },
            { "Shift", new[] { "Shift", "الوردية" } },
            { "ShiftNumber", new[] { "Shift number", "رقم الوردية" } },
            { "User", new[] { "Cashier", "الكاشير" } },
            { "OpeningCash", new[] { "Opening cash", "نقدية البداية" } },
            { "ClosedOn", new[] { "Closed at", "أُغلقت في" } },
            { "ExpectedCash", new[] { "Expected cash", "النقدية المتوقعة" } },
            { "CountedCash", new[] { "Counted cash", "النقدية المعدودة" } },
            { "ClosingNote", new[] { "Closing note", "ملاحظة الإغلاق" } },
            { "CorrectionNote", new[] { "Reason for the correction", "سبب التصحيح" } },
            { "Type", new[] { "Type", "النوع" } },
            { "Amount", new[] { "Amount", "المبلغ" } },
            { "Reason", new[] { "Reason", "السبب" } },
            { "Notes", new[] { "Notes", "ملاحظات" } },
            { "Status", new[] { "Status", "الحالة" } },
            { "ProductName", new[] { "Product", "المنتج" } },
            { "Product", new[] { "Product", "المنتج" } },
            { "Invoice", new[] { "Invoice", "الفاتورة" } },
            { "UnitPrice", new[] { "Unit price", "سعر الوحدة" } },
            { "UnitCost", new[] { "Unit cost", "تكلفة الوحدة" } },
            { "Quantity", new[] { "Quantity", "الكمية" } },
            { "DiscountPct", new[] { "Discount %", "الخصم %" } },
            { "DiscountAmt", new[] { "Discount", "الخصم" } },
            { "LineTotal", new[] { "Line total", "إجمالي السطر" } },
            { "Key", new[] { "Setting", "الإعداد" } },
            { "Value", new[] { "Value", "القيمة" } }
        };

        public static string Field(string field)
        {
            string[] info;
            return FieldInfo.TryGetValue(field ?? "", out info) ? T(info[0], info[1]) : field;
        }

        public static string Value(string field, string value)
        {
            if (string.IsNullOrEmpty(value)) return "—";
            if (value == "True") return T("Yes", "نعم");
            if (value == "False") return T("No", "لا");

            switch (field)
            {
                case "Status": return InvoiceStatusText.For(value);
                case "PaymentMethod": return ShiftText.Payment(value);
                case "Type": return ShiftText.Movement(value);
                case "Permission": return PermissionName(value);
                case "Key": return Setting(value);
                case "InvoiceDate":
                case "ClosedOn":   // stored in UTC, unlike the invoice's date
                    DateTime date;
                    if (DateTime.TryParseExact(value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                        return (field == "ClosedOn" ? AppTime.ToLocal(date) : date).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                    break;
            }

            return value;
        }

        /// <summary>"Field: old → new" (or "Field: value" for a new record), for exports.</summary>
        public static string ChangeText(AuditChange change)
        {
            string name = string.IsNullOrEmpty(change.Field) ? "" : Field(change.Field) + ": ";
            return change.Old == null
                ? name + Value(change.Field, change.New)
                : name + Value(change.Field, change.Old) + " → " + Value(change.Field, change.New);
        }

        /// <summary>The stored JSON as a list; text that isn't the expected JSON is shown as it is, never an error.</summary>
        public static List<AuditChange> Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new List<AuditChange>();

            try
            {
                return (JsonConvert.DeserializeObject<List<AuditChange>>(json) ?? new List<AuditChange>())
                    .Where(c => c != null).ToList();
            }
            catch (JsonException)
            {
                return new List<AuditChange> { new AuditChange { New = json } };
            }
        }

        // ---------- events ----------

        /// <summary>What an event says beyond its action: why a sign-in failed, the page refused, what was exported.</summary>
        public static string Note(string action, string label, bool knownUser)
        {
            switch (action)
            {
                case AuditActions.LoginFailed:
                    return knownUser
                        ? T("Wrong password, or the account is inactive", "كلمة مرور خاطئة أو حساب موقوف")
                        : T("No account has this username", "لا يوجد حساب بهذا الاسم");
                case AuditActions.LoginBlocked:
                    return T("Already signed in on another device", "مسجّل الدخول على جهاز آخر");
                case AuditActions.SessionTakeOver:
                    return T("Ended the session on the other device", "أنهى الجلسة على الجهاز الآخر");
                case AuditActions.Cleanup:   // "count|first day kept"
                    var parts = (label ?? "").Split('|');
                    return parts.Length == 2
                        ? T(parts[0] + " log entries from before " + parts[1], parts[0] + " سجل نشاط قبل " + parts[1])
                        : label;
                case AuditActions.Print when (label ?? "").Contains('|'):   // barcode labels: "labels|products"
                    var counts = label.Split('|');
                    return T("Barcode labels: " + counts[0] + ", products: " + counts[1], "ملصقات باركود: " + counts[0] + "، منتجات: " + counts[1]);
                case AuditActions.AccessDenied:
                case AuditActions.ExportExcel:
                case AuditActions.ExportPdf:
                    return label;
                default:
                    return null;
            }
        }

        /// <summary>True when the note is a page address (shown in the code font, left to right).</summary>
        public static bool NoteIsPath(string action)
        {
            return action == AuditActions.AccessDenied || action == AuditActions.ExportExcel || action == AuditActions.ExportPdf;
        }

        // ---------- people, devices, days ----------

        /// <summary>"Chrome on Windows" from the browser's user-agent text.</summary>
        public static string Device(string agent)
        {
            if (string.IsNullOrEmpty(agent)) return null;

            string browser = agent.Contains("Edg/") ? "Edge"
                : agent.Contains("OPR/") ? "Opera"
                : agent.Contains("Firefox/") ? "Firefox"
                : agent.Contains("Chrome/") ? "Chrome"
                : agent.Contains("Safari/") ? "Safari"
                : null;
            string system = agent.Contains("Android") ? "Android"
                : agent.Contains("iPhone") || agent.Contains("iPad") ? "iOS"
                : agent.Contains("Windows") ? "Windows"
                : agent.Contains("Mac OS X") ? "macOS"
                : agent.Contains("Linux") ? "Linux"
                : null;

            if (browser == null && system == null)
                return T("Other device", "جهاز آخر");

            return (browser ?? T("Browser", "متصفح")) + (system == null ? "" : T(" on ", " على ") + system);
        }

        public static string Initials(string name)
        {
            name = (name ?? "").Trim();
            return name.Length == 0 ? "?" : name.Substring(0, Math.Min(2, name.Length)).ToUpperInvariant();
        }

        /// <summary>"Thursday, 10 December 2026" in the user's language.</summary>
        public static string Day(DateTime date)
        {
            var culture = new CultureInfo(LanguageHelper.IsArabic() ? "ar-EG" : "en-GB");
            culture.DateTimeFormat.Calendar = new GregorianCalendar();
            return date.ToString("dddd, d MMMM yyyy", culture);
        }

        private static string T(string en, string ar)
        {
            return LanguageHelper.T(en, ar);
        }
    }
}
