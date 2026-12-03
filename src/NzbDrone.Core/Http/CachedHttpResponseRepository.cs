using System.Linq;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Http
{
    public interface ICachedHttpResponseRepository : IBasicRepository<CachedHttpResponse>
    {
        CachedHttpResponse FindByUrl(string url);
    }

    public class CachedHttpResponseRepository : BasicRepository<CachedHttpResponse>, ICachedHttpResponseRepository
    {
        public CachedHttpResponseRepository(ICacheDatabase database,
                                            IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public CachedHttpResponse FindByUrl(string url)
        {
            // Concurrent cache misses in older builds can leave several rows for a URL.
            // Prefer the newest response deterministically rather than breaking metadata
            // lookups with SingleOrDefault. Expired entries are refreshed by the service.
            return Query(x => x.Url == url)
                .OrderByDescending(x => x.LastRefresh)
                .ThenByDescending(x => x.Id)
                .FirstOrDefault();
        }
    }
}
