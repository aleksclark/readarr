using System.IO;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Test.Common;
using Readarr.Api.V1.MediaCovers;

namespace Readarr.Api.Test.MediaCovers
{
    [TestFixture]
    public class MediaCoverControllerFixture : TestBase<MediaCoverController>
    {
        private string _appData;

        [SetUp]
        public void SetUp()
        {
            _appData = Path.Combine(TempFolder, "appdata");
            Mocker.GetMock<IAppFolderInfo>().SetupGet(x => x.AppDataFolder).Returns(_appData);
        }

        [Test]
        public void should_serve_cached_book_cover_from_existing_mediacover_endpoint()
        {
            var expected = Path.Combine(_appData, "MediaCover", "Books", "42", "cover.jpg");
            Mocker.GetMock<IDiskProvider>().Setup(x => x.FileExists(expected)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(x => x.GetFileSize(expected)).Returns(1234);

            var result = Subject.GetBookMediaCover(42, "cover.jpg") as PhysicalFileResult;

            result.Should().NotBeNull();
            result.FileName.Should().Be(expected);
            result.ContentType.Should().Be("image/jpeg");
        }

        [Test]
        public void should_return_not_found_when_cached_book_cover_is_absent()
        {
            Mocker.GetMock<IDiskProvider>().Setup(x => x.FileExists(It.IsAny<string>())).Returns(false);

            var result = Subject.GetBookMediaCover(42, "cover.jpg");

            result.Should().BeOfType<NotFoundResult>();
        }

        [Test]
        public void should_fall_back_to_full_size_cover_for_missing_resized_cover()
        {
            var requested = Path.Combine(_appData, "MediaCover", "Books", "42", "cover-250.jpg");
            var fullSize = Path.Combine(_appData, "MediaCover", "Books", "42", "cover.jpg");

            Mocker.GetMock<IDiskProvider>().Setup(x => x.FileExists(requested)).Returns(false);
            Mocker.GetMock<IDiskProvider>().Setup(x => x.FileExists(fullSize)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(x => x.GetFileSize(fullSize)).Returns(1234);

            var result = Subject.GetBookMediaCover(42, "cover-250.jpg") as PhysicalFileResult;

            result.Should().NotBeNull();
            result.FileName.Should().Be(fullSize);
        }
    }
}
