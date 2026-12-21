using JobMan.Factories;

namespace JobMan.Tests.Mock
{
    internal class TestTimeResolver : DefaultTimeResolver
    {
        DateTimeOffset time;
        public override DateTimeOffset Now => this.time;

        public TestTimeResolver(DateTimeOffset time)
        {
            this.time = time;
        }

        public void Set(DateTimeOffset value)
        {
            this.time = value;
        }

        public void Advance(TimeSpan span)
        {
            this.time = this.time.Add(span);
        }
    }
}
