using System.IO;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Dukkan.Data;
using Dukkan.Services;
using Dukkan.Web.Helpers;
using Dukkan.Web.Infrastructure;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

services.AddHttpContextAccessor();
services.AddSingleton<BackgroundWork>();
services.AddHostedService(provider => provider.GetRequiredService<BackgroundWork>());

services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = AuthCookieHelper.CookieName;
    options.ExpireTimeSpan = System.TimeSpan.FromHours(SessionService.SessionHours);
    options.SlidingExpiration = true;
});

// the keys that protect the login cookie; a host that doesn't keep them would sign everyone out at each restart
if (builder.Configuration["KeysFolder"] is string keys && keys != "")
    services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, keys)));

services.AddControllersWithViews(options =>
{
    options.Filters.Add<RefuseMarkupFilter>();
    options.Filters.Add<RefusedFormFilter>();
    options.ModelBinderProviders.Insert(0, new ValueBinderProvider());
    options.ModelMetadataDetailsProviders.Add(new DefaultMessages());
}).AddJsonOptions(options =>
{
    options.JsonSerializerOptions.PropertyNamingPolicy = null;   // the scripts read the names as written in C#
    options.JsonSerializerOptions.Encoder = JavaScriptEncoder.Create(UnicodeRanges.All);
});
services.Configure<MvcViewOptions>(options =>
{
    options.HtmlHelperOptions.CheckBoxHiddenInputRenderMode = CheckBoxHiddenInputRenderMode.Inline;
    options.HtmlHelperOptions.FormInputRenderMode = FormInputRenderMode.AlwaysUseCurrentCulture;
    options.ClientModelValidatorProviders.Add(new WholeNumberRule());
});
services.AddSingleton<IHtmlGenerator, HtmlGenerator>();
services.AddSingleton(HtmlEncoder.Create(UnicodeRanges.All));   // send Arabic as letters, not as codes

var app = builder.Build();

var accessor = app.Services.GetRequiredService<IHttpContextAccessor>();
AppHost.ConnectionString = app.Configuration.GetConnectionString("DefaultConnection");
AppHost.EncryptionKey = app.Configuration["EncryptionKey"];
AppHost.UseRequest(() => accessor.HttpContext == null ? null : new WebRequest(accessor.HttpContext));
Ui.FilesFolder = app.Environment.WebRootPath;
AppHost.RunInBackground = app.Services.GetRequiredService<BackgroundWork>().Queue;

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler(new ExceptionHandlerOptions { ExceptionHandler = ErrorPage.Show });

app.UseStaticFiles();
app.UsePageRules();
app.UseAuthentication();
app.UseSignInWall();
app.MapControllerRoute("Default", "{controller=Home}/{action=Index}/{id?}");
app.Run();
