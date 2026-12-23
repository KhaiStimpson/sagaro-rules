using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Contoso
{
    /// <summary>One line per rule in Sagaro.Rules.Essentials, compiled into every project under src/.</summary>
    public sealed class PriceFeed
    {
        public DateTimeOffset ReadAt() => DateTimeOffset.UtcNow;                                      // SR5000

        public void Retry() => Thread.Sleep(100);                                                     // SR5010

        public string Read(Task<string> prices) => prices.Result;                                     // SR5011

        public HttpClient Connect(Uri feed) => new HttpClient { BaseAddress = feed };                 // SR5020

        public void Loaded(int count) => Console.WriteLine("Loaded {0} prices", count);               // SR5030, only where it is on
    }
}
