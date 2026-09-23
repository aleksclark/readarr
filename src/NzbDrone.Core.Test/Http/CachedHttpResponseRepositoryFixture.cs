using System;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration.Framework;
using NzbDrone.Core.Http;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Http
{
    [TestFixture]
    public class CachedHttpResponseRepositoryFixture : DbTest<CachedHttpResponseRepository, CachedHttpResponse>
    {
        protected override MigrationType MigrationType => MigrationType.Cache;

        private CachedHttpResponse Add(DateTime refreshed, string body)
        {
            return Subject.Insert(new CachedHttpResponse
            {
                Url = "https://openlibrary.org/works/OL1W.json",
                LastRefresh = refreshed,
                Expiry = refreshed.AddDays(1),
                StatusCode = 200,
                Value = body
            });
        }

        [Test]
        public void should_use_the_newest_of_duplicate_cache_rows()
        {
            var now = DateTime.UtcNow;
            var expected = Add(now, "newest");
            Add(now.AddMinutes(-1), "older-but-higher-id");

            Assert.That(Subject.FindByUrl(expected.Url).Id, Is.EqualTo(expected.Id));
            Assert.That(Subject.Count(), Is.EqualTo(2));
        }

        [Test]
        public void should_break_equal_timestamp_ties_by_id()
        {
            var now = DateTime.UtcNow;
            Add(now, "first");
            var expected = Add(now, "second");

            Assert.That(Subject.FindByUrl(expected.Url).Id, Is.EqualTo(expected.Id));
        }

        [Test]
        public void missing_cache_entry_should_return_null()
        {
            Assert.That(Subject.FindByUrl("https://openlibrary.org/works/OL2W.json"), Is.Null);
        }
    }
}
