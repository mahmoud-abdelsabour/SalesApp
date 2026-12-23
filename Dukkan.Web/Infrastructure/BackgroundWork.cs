using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dukkan.Web.Infrastructure
{
    /// <summary>Runs work one after another outside any request, until the site stops.</summary>
    public sealed class BackgroundWork : BackgroundService
    {
        private readonly Channel<Func<CancellationToken, Task>> queue = Channel.CreateUnbounded<Func<CancellationToken, Task>>();
        private readonly ILogger<BackgroundWork> log;

        public BackgroundWork(ILogger<BackgroundWork> log)
        {
            this.log = log;
        }

        public void Queue(Func<CancellationToken, Task> work)
        {
            queue.Writer.TryWrite(work);
        }

        protected override async Task ExecuteAsync(CancellationToken stopping)
        {
            await foreach (var work in queue.Reader.ReadAllAsync(stopping))
            {
                try
                {
                    await work(stopping);
                }
                catch (Exception ex) when (!stopping.IsCancellationRequested)
                {
                    log.LogError(ex, "Background work failed");
                }
            }
        }
    }
}
