using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Dukkan.Data
{
    /// <summary>
    /// What the website tells the layers below it when it starts, so that they don't depend on it.
    /// Without a website (Update-Database, tools) there is no request and nothing runs in the background.
    /// </summary>
    public static class AppHost
    {
        private static Func<IRequest> request = () => null;
        private static string connectionString;

        /// <summary>The database to use: the website's, also for commands run without it such as Update-Database.</summary>
        public static string ConnectionString
        {
            get { return connectionString ?? (connectionString = FromSettingsFile()); }
            set { connectionString = value; }
        }

        /// <summary>The key of the first versions' passwords (see EncryptionHelper).</summary>
        public static string EncryptionKey { get; set; }

        /// <summary>Runs work after the response, until the site stops; null when there is no website.</summary>
        public static Action<Func<CancellationToken, Task>> RunInBackground { get; set; }

        /// <summary>The web request being answered, or null when there is none.</summary>
        public static IRequest Request
        {
            get { return request(); }
        }

        public static void UseRequest(Func<IRequest> current)
        {
            request = current;
        }

        // the commands run in Dukkan.Data's output folder: look for the website's settings from there up
        private static string FromSettingsFile()
        {
            for (var folder = new DirectoryInfo(Directory.GetCurrentDirectory()); folder != null; folder = folder.Parent)
            {
                var file = Path.Combine(folder.FullName, "Dukkan.Web", "appsettings.json");
                if (File.Exists(file))
                    return (string)JObject.Parse(File.ReadAllText(file))["ConnectionStrings"]["DefaultConnection"];
            }
            throw new InvalidOperationException("The connection string was not found: Dukkan.Web/appsettings.json is missing.");
        }
    }

    /// <summary>The parts of a web request that the layers below the website use.</summary>
    public interface IRequest
    {
        string IpAddress { get; }
        string Browser { get; }

        /// <summary>The address as the browser sent it, without the site's name.</summary>
        string Url { get; }

        /// <summary>The signed-in user, or null.</summary>
        string Username { get; }

        /// <summary>Things remembered until the request ends; reading one that isn't there gives null.</summary>
        object this[string key] { get; set; }

        string GetCookie(string name);
        void SetCookie(string name, string value, DateTime expires);
    }
}
