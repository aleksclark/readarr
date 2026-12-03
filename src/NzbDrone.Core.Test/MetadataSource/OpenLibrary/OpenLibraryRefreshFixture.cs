using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Http;
using NzbDrone.Core.MetadataSource.OpenLibrary;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.OpenLibrary
{
    [TestFixture]
    public class OpenLibraryRefreshFixture : CoreTest<OpenLibraryProxy>
    {
        private Dictionary<string, (string Body, HttpStatusCode Status)> _responses;
        private List<string> _requests;

        [SetUp]
        public void Setup()
        {
            _responses = new Dictionary<string, (string, HttpStatusCode)>();
            _requests = new List<string>();
            Mocker.GetMock<ICachedHttpResponseService>()
                .Setup(x => x.Get(It.IsAny<HttpRequest>(), It.IsAny<bool>(), It.IsAny<TimeSpan>()))
                .Returns((HttpRequest request, bool useCache, TimeSpan ttl) =>
                {
                    var key = new Uri(request.Url.ToString()).PathAndQuery;
                    _requests.Add(key);
                    Assert.That(_responses.ContainsKey(key), Is.True, "Unexpected HTTP request: " + key);
                    var response = _responses[key];
                    return new HttpResponse(request, new HttpHeader(), response.Body, response.Status);
                });
        }

        private void Given(string path, object body, HttpStatusCode status = HttpStatusCode.OK)
        {
            _responses[path] = (JsonSerializer.Serialize(body), status);
        }

        private static object Work(string id, string author = "OL1A")
        {
            return new
            {
                key = "/works/" + id,
                title = "A book " + id,
                authors = new[] { new { author = new { key = "/authors/" + author } } }
            };
        }

        private static object Edition(string id)
        {
            return new { key = "/books/" + id, title = "An edition", works = new[] { new { key = "/works/OL1W" } } };
        }

        private void GivenBook()
        {
            Given("/works/OL1W.json", Work("OL1W"));
            Given("/works/OL1W/editions.json?limit=50&offset=0", new { size = 1, entries = new[] { Edition("OL1M") } });
            Given("/authors/OL1A.json", new { key = "/authors/OL1A", name = "An author" });
        }

        [Test]
        public void should_paginate_author_works_past_the_first_page()
        {
            Given("/authors/OL1A/works.json?limit=2&offset=0", new { size = 3, entries = new[] { Work("OL1W"), Work("OL2W") } });
            Given("/authors/OL1A/works.json?limit=2&offset=2", new { size = 3, entries = new[] { Work("OL3W") } });

            Assert.That(Subject.GetAuthorWorks("OL1A", 2).Select(w => w.WorkId), Is.EqualTo(new[] { "OL1W", "OL2W", "OL3W" }));
            Assert.That(_requests.Count, Is.EqualTo(2));
        }

        [Test]
        public void should_paginate_editions()
        {
            Given("/works/OL1W/editions.json?limit=2&offset=0", new { size = 3, entries = new[] { Edition("OL1M"), Edition("OL2M") } });
            Given("/works/OL1W/editions.json?limit=2&offset=2", new { size = 3, entries = new[] { Edition("OL3M") } });

            Assert.That(Subject.GetWorkEditions("OL1W", 2).Select(e => e.EditionId), Is.EqualTo(new[] { "OL1M", "OL2M", "OL3M" }));
        }

        [Test]
        public void should_fail_closed_when_a_later_page_is_unavailable()
        {
            Given("/authors/OL1A/works.json?limit=2&offset=0", new { size = 3, entries = new[] { Work("OL1W"), Work("OL2W") } });
            Given("/authors/OL1A/works.json?limit=2&offset=2", new { error = "unavailable" }, HttpStatusCode.ServiceUnavailable);

            Assert.Throws<HttpException>(() => Subject.GetAuthorWorks("OL1A", 2));
        }

        [Test]
        public void should_return_collected_works_when_a_later_page_is_empty()
        {
            // Huxley OL19767A advertises 1077 works then returns an empty page.
            // Throwing here made POST /api/v1/author unusable.
            Given("/authors/OL1A/works.json?limit=2&offset=0", new { size = 3, entries = new[] { Work("OL1W"), Work("OL2W") } });
            Given("/authors/OL1A/works.json?limit=2&offset=2", new { size = 3, entries = Array.Empty<object>() });

            Assert.That(Subject.GetAuthorWorks("OL1A", 2).Select(w => w.WorkId), Is.EqualTo(new[] { "OL1W", "OL2W" }));
        }

        [Test]
        public void should_reject_a_repeated_page_instead_of_looping()
        {
            var body = new { size = 4, entries = new[] { Work("OL1W"), Work("OL2W") } };
            Given("/authors/OL1A/works.json?limit=2&offset=0", body);
            Given("/authors/OL1A/works.json?limit=2&offset=2", body);

            Assert.Throws<InvalidOperationException>(() => Subject.GetAuthorWorks("OL1A", 2));
            Assert.That(_requests.Count, Is.EqualTo(2));
        }

        [Test]
        public void should_fail_closed_on_overlapping_pages()
        {
            Given("/authors/OL1A/works.json?limit=2&offset=0", new { size = 4, entries = new[] { Work("OL1W"), Work("OL2W") } });
            Given("/authors/OL1A/works.json?limit=2&offset=2", new { size = 4, entries = new[] { Work("OL2W"), Work("OL3W") } });
            Assert.Throws<InvalidOperationException>(() => Subject.GetAuthorWorks("OL1A", 2));
        }

        [TestCase(0)]
        [TestCase(1001)]
        public void should_validate_the_page_size(int limit)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Subject.GetAuthorWorks("OL1A", limit));
            Assert.That(_requests, Is.Empty);
        }

        [Test]
        public void should_reject_a_malformed_page_without_entries_or_size()
        {
            Given("/authors/OL1A/works.json?limit=50&offset=0", new { error = "not a catalogue" });
            Assert.Throws<InvalidOperationException>(() => Subject.GetAuthorWorks("OL1A"));
        }

        [Test]
        public void should_accept_a_genuinely_empty_catalogue()
        {
            Given("/authors/OL1A/works.json?limit=50&offset=0", new { size = 0, entries = Array.Empty<object>() });
            Assert.That(Subject.GetAuthorWorks("OL1A"), Is.Empty);
        }

        [Test]
        public void should_mark_discovery_books_as_partial_metadata()
        {
            Given("/authors/OL1A.json", new { key = "/authors/OL1A", name = "An author" });
            Given("/authors/OL1A/works.json?limit=50&offset=0", new { size = 1, entries = new[] { Work("OL1W") } });

            var book = Subject.GetAuthorInfo("OL1A").Books.Value.Single();
            Assert.That(book.IsPartialMetadata, Is.True);
            Assert.That(book.Editions.Value.Single().ForeignEditionId, Is.EqualTo("OL1W"));
        }

        [TestCase("OL1W")]
        [TestCase("OL1M")]
        public void should_return_an_author_id_not_a_work_id_in_the_book_info_contract(string id)
        {
            GivenBook();
            Given("/books/OL1M.json", Edition("OL1M"));

            var info = Subject.GetBookInfo(id);
            Assert.That(info.Item1, Is.EqualTo("OL1A"));
            Assert.That(info.Item2.ForeignBookId, Is.EqualTo("OL1W"));
            Assert.That(info.Item2.IsPartialMetadata, Is.False);
            Assert.That(info.Item3.Single().ForeignAuthorId, Is.EqualTo(info.Item1));
            Assert.That(_requests, Does.Not.Contain("/authors/OL1W.json"));
        }

        [TestCase("1654")]
        [TestCase("ecc-local-author")]
        [TestCase("OL1W")]
        [TestCase("OL1A\n")]
        [TestCase(null)]
        public void should_not_send_legacy_or_custom_author_ids_to_open_library(string id)
        {
            Assert.Throws<AuthorNotFoundException>(() => Subject.GetAuthorInfo(id));
            Assert.That(_requests, Is.Empty);
        }

        [TestCase("1179689")]
        [TestCase("ecc-local-sermon")]
        [TestCase("OL1A")]
        [TestCase(null)]
        public void should_not_guess_a_work_from_legacy_or_custom_book_ids(string id)
        {
            Assert.Throws<BookNotFoundException>(() => Subject.GetBookInfo(id));
            Assert.That(_requests, Is.Empty);
        }

        [Test]
        public void should_not_return_book_metadata_without_an_author_identity()
        {
            GivenBook();
            Given("/works/OL1W.json", new { key = "/works/OL1W", title = "No author", authors = Array.Empty<object>() });
            Assert.Throws<BookNotFoundException>(() => Subject.GetBookInfo("OL1W"));
        }

        [Test]
        public void should_handle_an_edition_whose_parent_work_is_missing()
        {
            Given("/books/OL1M.json", Edition("OL1M"));
            Given("/works/OL1W.json", new { error = "missing" }, HttpStatusCode.NotFound);
            Assert.Throws<BookNotFoundException>(() => Subject.GetBookInfo("OL1M"));
            Assert.That(_requests.Count, Is.EqualTo(2));
        }
    }
}
