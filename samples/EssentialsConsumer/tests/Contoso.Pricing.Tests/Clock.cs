using System;

namespace Contoso.Pricing.Tests
{
    public static class Clock
    {
        public static DateTimeOffset Timestamp() => DateTimeOffset.UtcNow; // nothing: test code
    }
}
