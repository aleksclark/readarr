using System.Collections.Generic;
using NUnit.Framework;
using NzbDrone.Core.Books;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MusicTests
{
    [TestFixture]
    public class RefreshSeriesPreservationFixture : CoreTest<RefreshSeriesService>
    {
        [Test]
        public void empty_provider_series_must_not_remove_existing_series_or_links()
        {
            var author = new Author { ForeignAuthorId = "OL1A", Series = new List<Series>() };

            Assert.That(Subject.RefreshSeriesInfo(1, new List<Series>(), author, true, false, null), Is.False);

            Mocker.GetMock<ISeriesService>().VerifyNoOtherCalls();
            Mocker.GetMock<ISeriesBookLinkService>().VerifyNoOtherCalls();
            Mocker.GetMock<IRefreshSeriesBookLinkService>().VerifyNoOtherCalls();
        }

        [Test]
        public void a_series_missing_from_provider_data_must_not_be_deleted()
        {
            var local = new Series { Id = 1, ForeignSeriesId = "legacy-series", Title = "Local series" };

            Assert.That(Subject.RefreshEntityInfo(local, new List<Series>(), null, true, false, null), Is.False);

            Mocker.GetMock<ISeriesService>().VerifyNoOtherCalls();
            Mocker.GetMock<ISeriesBookLinkService>().VerifyNoOtherCalls();
            ExceptionVerification.ExpectedErrors(1);
        }
    }
}
