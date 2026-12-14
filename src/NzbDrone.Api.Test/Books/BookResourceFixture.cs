using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Books;
using Readarr.Api.V1.Books;
using AuthorStatistics = NzbDrone.Core.AuthorStats.AuthorStatistics;
using IAuthorStatisticsService = NzbDrone.Core.AuthorStats.IAuthorStatisticsService;
using IMapCoversToLocal = NzbDrone.Core.MediaCover.IMapCoversToLocal;
using MediaCoverModel = NzbDrone.Core.MediaCover.MediaCover;
using MediaCoverService = NzbDrone.Core.MediaCover.MediaCoverService;
using MediaCoverTypes = NzbDrone.Core.MediaCover.MediaCoverTypes;

namespace Readarr.Api.Test.Books
{
    [TestFixture]
    public class BookResourceFixture
    {
        [Test]
        public void should_expose_canonical_work_title_alongside_selected_edition_title()
        {
            var book = GivenBook();
            book.Title = "The Left Hand of Darkness";
            var multipart = new Edition
            {
                Id = 100,
                BookId = book.Id,
                Title = "The Left Hand of Darkness (unabridged audio)",
                ForeignEditionId = "OL100M",
                Monitored = false
            };
            var selected = new Edition
            {
                Id = 101,
                BookId = book.Id,
                Title = "The Left Hand of Darkness (paperback)",
                ForeignEditionId = "OL101M",
                Monitored = true,
                Images = new List<MediaCoverModel>
                {
                    new MediaCoverModel(MediaCoverTypes.Cover, "https://covers.example/selected.jpg")
                }
            };
            book.Editions = new List<Edition> { multipart, selected };

            var resource = book.ToResource();

            resource.Title.Should().Be("The Left Hand of Darkness (paperback)");
            resource.WorkTitle.Should().Be("The Left Hand of Darkness");
            resource.ForeignEditionId.Should().Be("OL101M");
            resource.Images.Should().ContainSingle(x => x.CoverType == MediaCoverTypes.Cover);
            resource.Images.Single().Url.Should().Be("https://covers.example/selected.jpg");
        }

        [Test]
        public void should_use_work_title_when_no_edition_is_monitored()
        {
            var book = GivenBook();
            book.Title = "A Wizard of Earthsea";
            book.Editions = new List<Edition>
            {
                new Edition { Id = 100, BookId = book.Id, Title = "Audiobook", Monitored = false }
            };

            var resource = book.ToResource();

            resource.Title.Should().Be("A Wizard of Earthsea");
            resource.WorkTitle.Should().Be("A Wizard of Earthsea");
            resource.ForeignEditionId.Should().BeNull();
            resource.Images.Should().BeEmpty();
        }

        [Test]
        public void should_not_borrow_cover_from_unmonitored_edition()
        {
            var book = GivenBook();
            book.Title = "The Tombs of Atuan";
            var multipart = new Edition
            {
                Id = 100,
                BookId = book.Id,
                Title = "Unabridged multipart recording",
                Monitored = false,
                Images = new List<MediaCoverModel>
                {
                    new MediaCoverModel(MediaCoverTypes.Cover, "https://covers.example/multipart.jpg")
                }
            };
            var selected = new Edition
            {
                Id = 101,
                BookId = book.Id,
                Title = "Single-file recording",
                Monitored = true,
                Images = new List<MediaCoverModel>()
            };
            book.Editions = new List<Edition> { multipart, selected };

            var resource = book.ToResource();

            resource.Images.Should().BeEmpty();
            resource.ForeignEditionId.Should().Be(selected.ForeignEditionId);
        }

        [Test]
        public void author_filtered_book_list_should_map_selected_cover_to_local_mediacover_path()
        {
            var controller = new BookControllerHarness();
            var (book, author) = controller.GivenAuthorWithBook();
            var selected = book.Editions.Value.Single(x => x.Monitored);

            var resources = controller.Subject.GetBooks(author.Id, new List<int>(), null, false);
            var resource = resources.Single();

            resource.Id.Should().Be(book.Id);
            resource.WorkTitle.Should().Be(book.Title);
            resource.Images.Should().ContainSingle(x => x.CoverType == MediaCoverTypes.Cover);
            var cover = resource.Images.Single();
            cover.Url.Should().StartWith($"/MediaCover/Books/{book.Id}/cover.jpg");
            cover.Url.Should().Contain("?lastWrite=");
            cover.RemoteUrl.Should().Be("https://covers.example/selected.jpg");
        }

        [Test]
        public void author_filtered_book_list_should_leave_images_empty_when_selected_edition_has_no_cover()
        {
            var controller = new BookControllerHarness();
            var (book, author) = controller.GivenAuthorWithBook(includeSelectedCover: false);
            var unmonitored = book.Editions.Value.Single(x => !x.Monitored);
            unmonitored.Images = new List<MediaCoverModel>
            {
                new MediaCoverModel(MediaCoverTypes.Cover, "https://covers.example/unselected.jpg")
            };

            var resources = controller.Subject.GetBooks(author.Id, new List<int>(), null, false);
            var resource = resources.Single();

            resource.Images.Should().BeEmpty();
        }

        [Test]
        public void book_resource_json_should_include_work_title_and_cover_metadata()
        {
            var book = GivenBook();
            book.Title = "Canonical Work";
            var selected = new Edition
            {
                Id = 101,
                BookId = book.Id,
                Title = "Selected Edition",
                Monitored = true,
                Images = new List<MediaCoverModel>
                {
                    new MediaCoverModel(MediaCoverTypes.Cover, "/MediaCover/Books/42/cover.jpg?lastWrite=123")
                }
            };
            book.Editions = new List<Edition> { selected };

            var resource = book.ToResource();
            var json = STJson.ToJson(resource);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            root.GetProperty("title").GetString().Should().Be("Selected Edition");
            root.GetProperty("workTitle").GetString().Should().Be("Canonical Work");
            var image = root.GetProperty("images")[0];
            image.GetProperty("coverType").GetString().Should().Be("cover");
            image.GetProperty("url").GetString().Should().StartWith("/MediaCover/Books/42/cover.jpg");
        }

        private static Book GivenBook()
        {
            return new Book
            {
                Id = 42,
                AuthorMetadataId = 11,
                Title = "Work",
                TitleSlug = "work",
                Links = new List<Links>(),
                Genres = new List<string>(),
                Author = new Author
                {
                    Id = 7,
                    AuthorMetadataId = 11,
                    Metadata = new AuthorMetadata { Id = 11, Name = "Author" }
                }
            };
        }

        private sealed class BookControllerHarness
        {
            private readonly Book _book;
            private readonly Author _author;

            public BookControllerHarness()
            {
                Mocker = new NzbDrone.Test.Common.AutoMoq.AutoMoqer();

                _author = new Author
                {
                    Id = 7,
                    AuthorMetadataId = 11,
                    Path = "/library/Author",
                    Metadata = new AuthorMetadata
                    {
                        Id = 11,
                        Name = "Author",
                        SortNameLastFirst = "Author"
                    }
                };

                var unmonitored = new Edition
                {
                    Id = 100,
                    BookId = 42,
                    Title = "Unabridged multipart recording",
                    ForeignEditionId = "OL100M",
                    Monitored = false,
                    Images = new List<MediaCoverModel>()
                };
                var selected = new Edition
                {
                    Id = 101,
                    BookId = 42,
                    Title = "Single-file recording",
                    ForeignEditionId = "OL101M",
                    Monitored = true,
                    Images = new List<MediaCoverModel>
                    {
                        new MediaCoverModel(MediaCoverTypes.Cover, "https://covers.example/selected.jpg")
                    }
                };

                _book = GivenBook();
                _book.Title = "Canonical Work";
                _book.Author = _author;
                _book.AuthorMetadataId = _author.AuthorMetadataId;
                _book.Editions = new List<Edition> { unmonitored, selected };
                unmonitored.Book = _book;
                selected.Book = _book;

                Mocker.GetMock<IAuthorService>().Setup(x => x.GetAuthor(_author.Id)).Returns(_author);
                Mocker.GetMock<IBookService>().Setup(x => x.GetBooksByAuthor(_author.Id)).Returns(new List<Book> { _book });
                Mocker.GetMock<IEditionService>().Setup(x => x.GetEditionsByAuthor(_author.Id))
                    .Returns(new List<Edition> { unmonitored, selected });
                Mocker.GetMock<ISeriesBookLinkService>().Setup(x => x.GetLinksByBook(It.IsAny<List<int>>()))
                    .Returns(new List<SeriesBookLink>());
                Mocker.GetMock<IAuthorStatisticsService>().Setup(x => x.AuthorStatistics())
                    .Returns(new List<AuthorStatistics>());
                Mocker.GetMock<NzbDrone.Core.Configuration.IConfigFileProvider>().SetupGet(x => x.UrlBase).Returns(string.Empty);
                Mocker.GetMock<NzbDrone.Common.Disk.IDiskProvider>().Setup(x => x.FileExists(It.IsAny<string>())).Returns(true);
                Mocker.GetMock<NzbDrone.Common.Disk.IDiskProvider>().Setup(x => x.FileGetLastWrite(It.IsAny<string>()))
                    .Returns(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));
                Mocker.GetMock<IAppFolderInfo>().SetupGet(x => x.AppDataFolder).Returns(Path.GetTempPath());

                var coverMapper = Mocker.Resolve<MediaCoverService>();
                Mocker.SetConstant<IMapCoversToLocal>(coverMapper);
                Subject = Mocker.Resolve<BookController>();
            }

            public NzbDrone.Test.Common.AutoMoq.AutoMoqer Mocker { get; }

            public BookController Subject { get; }

            public (Book Book, Author Author) GivenAuthorWithBook(bool includeSelectedCover = true)
            {
                if (!includeSelectedCover)
                {
                    _book.Editions.Value.Single(x => x.Monitored).Images = new List<MediaCoverModel>();
                }

                return (_book, _author);
            }
        }
    }
}
