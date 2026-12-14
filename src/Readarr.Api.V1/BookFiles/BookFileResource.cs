using System;
using System.Linq;
using NzbDrone.Core.Books;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;
using Readarr.Http.REST;

namespace Readarr.Api.V1.BookFiles
{
    public class BookFileResource : RestResource
    {
        public int AuthorId { get; set; }
        public int BookId { get; set; }
        public int? EditionId { get; set; }
        public string ForeignEditionId { get; set; }
        public string EditionTitle { get; set; }
        public int? TrackNumber { get; set; }
        public int? DiscNumber { get; set; }
        public string Path { get; set; }
        public long Size { get; set; }
        public DateTime DateAdded { get; set; }
        public QualityModel Quality { get; set; }
        public int QualityWeight { get; set; }
        public int? IndexerFlags { get; set; }
        public MediaInfoResource MediaInfo { get; set; }

        public bool QualityCutoffNotMet { get; set; }
        public ParsedTrackInfo AudioTags { get; set; }
    }

    public static class BookFileResourceMapper
    {
        private static int QualityWeight(QualityModel quality)
        {
            if (quality == null)
            {
                return 0;
            }

            var qualityWeight = Quality.DefaultQualityDefinitions.Single(q => q.Quality == quality.Quality).Weight;
            qualityWeight += quality.Revision.Real * 10;
            qualityWeight += quality.Revision.Version;
            return qualityWeight;
        }

        public static BookFileResource ToResource(this BookFile model)
        {
            if (model == null)
            {
                return null;
            }

            var loadedEdition = model.GetLoadedEdition();
            var edition = model.GetAssociatedEdition(loadedEdition);

            return new BookFileResource
            {
                Id = model.Id,
                BookId = loadedEdition?.BookId ?? 0,
                EditionId = model.EditionId > 0 ? model.EditionId : (int?)null,
                ForeignEditionId = NonEmpty(edition?.ForeignEditionId),
                EditionTitle = NonEmpty(edition?.Title),
                TrackNumber = model.Part > 0 ? model.Part : (int?)null,
                Path = model.Path,
                Size = model.Size,
                DateAdded = model.DateAdded,
                Quality = model.Quality,
                QualityWeight = QualityWeight(model.Quality),
                MediaInfo = model.MediaInfo.ToResource()
            };
        }

        public static BookFileResource ToResource(this BookFile model, NzbDrone.Core.Books.Author author, IUpgradableSpecification upgradableSpecification)
        {
            if (model == null)
            {
                return null;
            }

            var loadedEdition = model.GetLoadedEdition();
            var edition = model.GetAssociatedEdition(loadedEdition);

            return new BookFileResource
            {
                Id = model.Id,

                AuthorId = author.Id,
                BookId = loadedEdition?.BookId ?? 0,
                EditionId = model.EditionId > 0 ? model.EditionId : (int?)null,
                ForeignEditionId = NonEmpty(edition?.ForeignEditionId),
                EditionTitle = NonEmpty(edition?.Title),
                TrackNumber = model.Part > 0 ? model.Part : (int?)null,
                Path = model.Path,
                Size = model.Size,
                DateAdded = model.DateAdded,
                Quality = model.Quality,
                QualityWeight = QualityWeight(model.Quality),
                MediaInfo = model.MediaInfo.ToResource(),
                QualityCutoffNotMet = upgradableSpecification.QualityCutoffNotMet(author.QualityProfile.Value, model.Quality),
                IndexerFlags = (int)model.IndexerFlags
            };
        }

        private static string NonEmpty(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        private static Edition GetLoadedEdition(this BookFile model)
        {
            // Author/book/list queries already join the edition. Do not trigger a
            // lazy-load here: doing that once per file would turn a list request
            // into N+1 database queries.
            return model.Edition != null && model.Edition.IsLoaded ? model.Edition.Value : null;
        }

        private static Edition GetAssociatedEdition(this BookFile model, Edition loadedEdition)
        {
            if (model.EditionId <= 0 || loadedEdition == null || loadedEdition.Id != model.EditionId)
            {
                return null;
            }

            return loadedEdition;
        }
    }
}
