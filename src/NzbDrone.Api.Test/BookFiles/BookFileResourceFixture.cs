using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions;
using System.Linq;
using System.Text.Json;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Books;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Test.Common;
using Readarr.Api.V1.BookFiles;

namespace Readarr.Api.Test.BookFiles
{
    [TestFixture]
    public class BookFileResourceFixture : TestBase<BookFileController>
    {
        private Author _author;
        private Book _book;
        private Edition _multipartEdition;
        private Edition _singleEdition;

        [SetUp]
        public void SetUp()
        {
            _author = new Author
            {
                Id = 7,
                AuthorMetadataId = 11,
                Metadata = new AuthorMetadata { Id = 11, Name = "Test Author" },
                QualityProfile = new QualityProfile()
            };

            _book = new Book
            {
                Id = 42,
                AuthorMetadataId = 11,
                Title = "The Work",
                Author = _author,
                Editions = new List<Edition>()
            };

            _multipartEdition = new Edition
            {
                Id = 100,
                BookId = _book.Id,
                ForeignEditionId = "OL100M",
                Title = "Unabridged multipart recording",
                Monitored = false,
                Book = _book
            };

            _singleEdition = new Edition
            {
                Id = 101,
                BookId = _book.Id,
                ForeignEditionId = "OL101M",
                Title = "Single-file recording",
                Monitored = true,
                Book = _book
            };

            Mocker.GetMock<IUpgradableSpecification>()
                .Setup(x => x.QualityCutoffNotMet(It.IsAny<QualityProfile>(), It.IsAny<QualityModel>(), It.IsAny<QualityModel>()))
                .Returns(false);
        }

        [Test]
        public void author_list_should_link_each_file_to_its_actual_edition()
        {
            var multipart = GivenFile(1, _multipartEdition, "/library/work/part 01.mp3", 1);
            var single = GivenFile(2, _singleEdition, "/library/work/single.mp3", 0);
            var files = new List<BookFile> { multipart, single };

            Mocker.GetMock<IMediaFileService>().Setup(x => x.GetFilesByAuthor(_author.Id)).Returns(files);
            Mocker.GetMock<IAuthorService>().Setup(x => x.GetAuthor(_author.Id)).Returns(_author);

            var resources = Subject.GetBookFiles(_author.Id, new List<int>(), new List<int>(), null);

            resources.Should().HaveCount(2);
            resources[0].AuthorId.Should().Be(_author.Id);
            resources[0].BookId.Should().Be(_book.Id);
            resources[0].EditionId.Should().Be(_multipartEdition.Id);
            resources[0].ForeignEditionId.Should().Be("OL100M");
            resources[0].EditionTitle.Should().Be("Unabridged multipart recording");
            resources[0].TrackNumber.Should().Be(1);

            resources[1].EditionId.Should().Be(_singleEdition.Id);
            resources[1].ForeignEditionId.Should().Be("OL101M");
            resources[1].EditionTitle.Should().Be("Single-file recording");
            resources[1].TrackNumber.Should().BeNull();
        }

        [Test]
        public void book_list_should_link_files_to_unmonitored_and_selected_editions()
        {
            var multipart = GivenFile(1, _multipartEdition, "/library/work/part 01.mp3", 2);
            var single = GivenFile(2, _singleEdition, "/library/work/single.mp3", 1);

            Mocker.GetMock<IBookService>().Setup(x => x.GetBook(_book.Id)).Returns(_book);
            Mocker.GetMock<IAuthorService>().Setup(x => x.GetAuthor(_author.Id)).Returns(_author);
            Mocker.GetMock<IMediaFileService>().Setup(x => x.GetFilesByBook(_book.Id))
                .Returns(new List<BookFile> { multipart, single });

            var resources = Subject.GetBookFiles(null, new List<int>(), new List<int> { _book.Id }, null);

            resources.Should().HaveCount(2);
            resources.Select(x => x.EditionId).Should().Equal(_multipartEdition.Id, _singleEdition.Id);
            resources.Select(x => x.EditionTitle).Should().Equal("Unabridged multipart recording", "Single-file recording");
        }

        [Test]
        public void bookfile_ids_should_be_serialized_with_edition_fields_and_null_optional_fields_omitted()
        {
            var file = GivenFile(1, _multipartEdition, "/library/work/part 01.mp3", 3);
            file.Part = 3;

            Mocker.GetMock<IMediaFileService>().Setup(x => x.Get(It.IsAny<IEnumerable<int>>()))
                .Returns(new List<BookFile> { file });

            var resources = Subject.GetBookFiles(null, new List<int> { file.Id }, new List<int>(), null);

            var json = STJson.ToJson(resources);
            using var document = JsonDocument.Parse(json);
            var item = document.RootElement[0];

            item.GetProperty("editionId").GetInt32().Should().Be(_multipartEdition.Id);
            item.GetProperty("foreignEditionId").GetString().Should().Be("OL100M");
            item.GetProperty("editionTitle").GetString().Should().Be("Unabridged multipart recording");
            item.GetProperty("trackNumber").GetInt32().Should().Be(3);
            item.TryGetProperty("discNumber", out _).Should().BeFalse();
        }

        [Test]
        public void single_file_should_use_persisted_part_not_parser_track_for_track_number()
        {
            var file = GivenFile(1, _multipartEdition, "/library/work/part 01.mp3", 4);

            Mocker.GetMock<IMediaFileService>().Setup(x => x.Get(file.Id)).Returns(file);
            Mocker.GetMock<IMetadataTagService>().Setup(x => x.ReadTags(It.IsAny<FileInfoBase>()))
                .Returns(new ParsedTrackInfo
                {
                    TrackNumbers = new[] { 99 },
                    DiscNumber = 2
                });

            var resource = Subject.GetResourceByIdWithErrorHandler(file.Id).Value;

            resource.EditionId.Should().Be(_multipartEdition.Id);
            resource.ForeignEditionId.Should().Be("OL100M");
            resource.TrackNumber.Should().Be(4);
            resource.DiscNumber.Should().BeNull();
            resource.AudioTags.TrackNumbers.Should().Equal(99);
        }

        [Test]
        public void unmapped_file_should_preserve_bookid_zero_and_omit_edition_and_ordering_claims()
        {
            var file = new BookFile
            {
                Id = 5,
                EditionId = 0,
                Part = 0,
                Path = "/library/unmapped/unknown.mp3",
                Quality = new QualityModel(Quality.MP3),
                Edition = new LazyLoaded<Edition>()
            };

            Mocker.GetMock<IMediaFileService>().Setup(x => x.GetUnmappedFiles())
                .Returns(new List<BookFile> { file });

            var resources = Subject.GetBookFiles(null, new List<int>(), new List<int>(), true);
            var resource = resources.Single();

            resource.BookId.Should().Be(0);
            resource.EditionId.Should().BeNull();
            resource.ForeignEditionId.Should().BeNull();
            resource.EditionTitle.Should().BeNull();
            resource.TrackNumber.Should().BeNull();
            resource.DiscNumber.Should().BeNull();

            var json = STJson.ToJson(resources);
            using var document = JsonDocument.Parse(json);
            var item = document.RootElement[0];

            item.TryGetProperty("editionId", out _).Should().BeFalse();
            item.TryGetProperty("foreignEditionId", out _).Should().BeFalse();
            item.TryGetProperty("editionTitle", out _).Should().BeFalse();
            item.TryGetProperty("trackNumber", out _).Should().BeFalse();
            item.TryGetProperty("discNumber", out _).Should().BeFalse();
        }

        [Test]
        public void mapper_should_not_trigger_lazy_loading_for_list_paths()
        {
            var edition = new TrackingLazyLoaded<Edition>();
            var file = new BookFile
            {
                Id = 8,
                EditionId = 123,
                Part = 0,
                Path = "/library/work/no-lazy.mp3",
                Quality = new QualityModel(Quality.MP3),
                Edition = edition
            };

            var resource = file.ToResource();

            resource.EditionId.Should().Be(123);
            resource.BookId.Should().Be(0);
            resource.ForeignEditionId.Should().BeNull();
            resource.EditionTitle.Should().BeNull();
            edition.LazyLoadCalled.Should().BeFalse("list queries join editions and must not become N+1 queries");
        }

        [Test]
        public void mapper_should_preserve_bookid_from_loaded_edition_without_claiming_unmapped_edition()
        {
            var edition = new Edition { Id = 100, BookId = _book.Id, ForeignEditionId = "OL100M", Title = "Edition" };
            var file = new BookFile
            {
                Id = 9,
                EditionId = 0,
                Part = 0,
                Path = "/library/work/unmapped.mp3",
                Quality = new QualityModel(Quality.MP3),
                Edition = edition
            };

            var resource = file.ToResource();

            resource.BookId.Should().Be(_book.Id);
            resource.EditionId.Should().BeNull();
            resource.ForeignEditionId.Should().BeNull();
            resource.EditionTitle.Should().BeNull();
        }

        private static BookFile GivenFile(int id, Edition edition, string path, int part)
        {
            return new BookFile
            {
                Id = id,
                EditionId = edition.Id,
                Part = part,
                Path = path,
                Size = 1234,
                Quality = new QualityModel(Quality.MP3),
                Edition = edition
            };
        }

        private sealed class TrackingLazyLoaded<T> : LazyLoaded<T>
        {
            public bool LazyLoadCalled { get; private set; }

            public override void LazyLoad()
            {
                LazyLoadCalled = true;
                base.LazyLoad();
            }
        }
    }
}