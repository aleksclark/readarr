using System;
using System.Collections.Generic;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Books;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MusicTests
{
    [TestFixture]
    public class RefreshBookPreservationFixture : CoreTest<RefreshBookService>
    {
        private AuthorMetadata _metadata;
        private Author _author;
        private Book _local;
        private Edition _legacyEdition;

        [SetUp]
        public void Setup()
        {
            _metadata = new AuthorMetadata { Id = 5, ForeignAuthorId = "OL1A", Name = "Local author" };
            _author = new Author { Id = 4, AuthorMetadataId = 5, Metadata = _metadata };
            _legacyEdition = new Edition { Id = 20, BookId = 10, ForeignEditionId = "123456", Title = "Local edition", Monitored = true };
            _local = new Book
            {
                Id = 10,
                ForeignBookId = "OL1W",
                Title = "Local title",
                AuthorMetadataId = 5,
                AuthorMetadata = _metadata,
                Author = _author,
                Editions = new List<Edition> { _legacyEdition },
                AddOptions = new AddBookOptions { AddType = BookAddType.Automatic }
            };
            _legacyEdition.Book = _local;
            Mocker.GetMock<IAuthorService>().Setup(x => x.FindById("OL1A")).Returns(_author);
            Mocker.GetMock<IBookService>().Setup(x => x.GetBook(10)).Returns(_local);
            Mocker.GetMock<IEditionService>()
                .Setup(x => x.GetEditionsForRefresh(10, It.IsAny<List<string>>()))
                .Returns(new List<Edition> { _legacyEdition });
            Mocker.GetMock<IMediaFileService>().Setup(x => x.GetFilesByBook(10)).Returns(new List<BookFile>());
            Mocker.SetConstant<IRefreshEditionService>(Mocker.Resolve<RefreshEditionService>());
        }

        private Book GivenRemoteBook(string authorId = "OL1A")
        {
            var remote = new Book
            {
                ForeignBookId = "OL1W",
                Title = "Verified title",
                Editions = new List<Edition>
                {
                    new Edition { ForeignEditionId = "OL1M", Title = "Remote edition", Monitored = false }
                }
            };
            var metadata = new AuthorMetadata { ForeignAuthorId = authorId, Name = "Remote author" };
            Mocker.GetMock<IProvideBookInfo>().Setup(x => x.GetBookInfo("OL1W"))
                .Returns(Tuple.Create(authorId, remote, new List<AuthorMetadata> { metadata }));
            return remote;
        }

        [TestCase("12345")]
        [TestCase("ecc-custom-sermon")]
        [TestCase("OL1W")]
        public void missing_automatic_book_without_files_must_not_be_deleted(string id)
        {
            _local.ForeignBookId = id;
            Mocker.GetMock<IProvideBookInfo>().Setup(x => x.GetBookInfo(id)).Throws(new BookNotFoundException(id));

            Assert.That(Subject.RefreshBookInfo(_local, new List<Book>(), null, false), Is.False);

            Mocker.GetMock<IBookService>().Verify(x => x.DeleteBook(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
            Mocker.GetMock<IBookService>().Verify(x => x.UpdateMany(It.IsAny<List<Book>>()), Times.Never());
            Mocker.GetMock<IEditionService>().Verify(x => x.DeleteMany(It.IsAny<List<Edition>>()), Times.Never());
            Assert.That(_local.AuthorMetadataId, Is.EqualTo(5));
            Assert.That(_legacyEdition.Monitored, Is.True);
            ExceptionVerification.ExpectedErrors(2);
        }

        [Test]
        public void manual_refresh_of_missing_custom_book_must_not_dereference_null()
        {
            _local.ForeignBookId = "ecc-custom-sermon";
            _local.AddOptions = null;
            Mocker.GetMock<IProvideBookInfo>().Setup(x => x.GetBookInfo(_local.ForeignBookId))
                .Throws(new BookNotFoundException(_local.ForeignBookId));

            Assert.That(Subject.RefreshBookInfo(_local), Is.False);
            Mocker.GetMock<IBookService>().Verify(x => x.DeleteBook(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_hydrate_summaries_and_preserve_missing_local_editions_and_monitoring()
        {
            GivenRemoteBook();
            var summary = new Book
            {
                ForeignBookId = "OL1W",
                Title = "Discovery summary",
                IsPartialMetadata = true,
                Editions = new List<Edition> { new Edition { ForeignEditionId = "OL1W", Monitored = true } }
            };

            Subject.RefreshBookInfo(_local, new List<Book> { summary }, _author, false);

            Mocker.GetMock<IProvideBookInfo>().Verify(x => x.GetBookInfo("OL1W"), Times.Once());
            Assert.That(_local.Title, Is.EqualTo("Verified title"));
            Assert.That(_local.Id, Is.EqualTo(10));
            Assert.That(_local.AuthorMetadataId, Is.EqualTo(5));
            Assert.That(_legacyEdition.Id, Is.EqualTo(20));
            Assert.That(_legacyEdition.BookId, Is.EqualTo(10));
            Assert.That(_legacyEdition.ForeignEditionId, Is.EqualTo("123456"));
            Assert.That(_legacyEdition.Monitored, Is.True);
            Mocker.GetMock<IEditionService>()
                .Verify(x => x.DeleteMany(It.Is<List<Edition>>(e => e.Count > 0)), Times.Never());
            Mocker.GetMock<IMediaFileService>().Verify(x => x.Update(It.IsAny<List<BookFile>>()), Times.Never());
        }

        [Test]
        public void author_mismatch_must_not_reparent_or_overwrite_a_local_author_identity()
        {
            GivenRemoteBook("OL2A");

            Assert.That(Subject.RefreshBookInfo(_local), Is.False);

            Assert.That(_metadata.Id, Is.EqualTo(5));
            Assert.That(_metadata.ForeignAuthorId, Is.EqualTo("OL1A"));
            Assert.That(_local.Title, Is.EqualTo("Local title"));
            Mocker.GetMock<IBookService>().Verify(x => x.UpdateMany(It.IsAny<List<Book>>()), Times.Never());
            Mocker.GetMock<IAddAuthorService>().Verify(x => x.AddAuthor(It.IsAny<Author>(), It.IsAny<bool>()), Times.Never());
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_preserve_local_coauthor_instead_of_moving_to_the_primary_author()
        {
            var remote = GivenRemoteBook();
            Mocker.GetMock<IProvideBookInfo>().Setup(x => x.GetBookInfo("OL1W"))
                .Returns(Tuple.Create("OL2A", remote, new List<AuthorMetadata>
                {
                    new AuthorMetadata { ForeignAuthorId = "OL2A" },
                    new AuthorMetadata { ForeignAuthorId = "OL1A" }
                }));

            Subject.RefreshBookInfo(_local);

            Assert.That(_local.AuthorMetadataId, Is.EqualTo(5));
            Assert.That(_metadata.ForeignAuthorId, Is.EqualTo("OL1A"));
            Mocker.GetMock<IAddAuthorService>().Verify(x => x.AddAuthor(It.IsAny<Author>(), It.IsAny<bool>()), Times.Never());
            Mocker.GetMock<IProvideAuthorInfo>().VerifyNoOtherCalls();
        }
    }
}
