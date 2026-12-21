using JobMan.Factories;
using System;

namespace JobMan.Tests.Mock
{
    internal class TestTimeResolver : DefaultTimeResolver
    {
        DateTimeOffset time;
        public override DateTimeOffset Now => time;

        public TestTimeResolver(DateTimeOffset time)
        {
            this.time = time;
        }
    }
}
