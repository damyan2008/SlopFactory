using System.Net;
using Meth.Data;
using Meth.Models;
using Meth.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Meth.Tests
{
    public sealed class TestCatalogueTests : IDisposable
    {
        private readonly SqlServerDatabaseFixture fixture = new();
        private readonly WebApplicationFactory<Program> app;
        private readonly HttpClient client;

        public TestCatalogueTests()
        {
            app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.UseSetting("ConnectionStrings:DefaultConnection", fixture.ConnectionString);
                builder.ConfigureTestServices(services =>
                    services.ConfigureDbContext<ApplicationDbContext>(options => options.UseSqlServer(fixture.ConnectionString)));
            });
            client = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        }

        public void Dispose()
        {
            client.Dispose();
            app.Dispose();
            fixture.Dispose();
        }

        [Fact]
        public async Task Empty_catalogue_shows_a_message()
        {
            await AddTestAsync("Draft test", isPublished: false, "Fractions");

            var html = await client.GetStringAsync("/Tests");

            Assert.Contains("No tests available yet", html);
            Assert.DoesNotContain("Draft test", html);
        }

        [Fact]
        public async Task Catalogue_lists_only_available_tests_with_their_summary_and_details_link()
        {
            var hardId = await AddTestAsync("Hard test", isPublished: true, Difficulty.Hard, "Functions");
            var easyId = await AddTestAsync("Easy test", isPublished: true, Difficulty.Easy, "Sequences", "Fractions", "Sequences");
            await AddTestAsync("Draft test", isPublished: false, "Roots");
            await AddTestAsync("Test without questions", isPublished: true);

            await using (var db = fixture.CreateContext())
            {
                var tests = await new TestCatalogueService(db).ListAsync();
                Assert.Equal(new[] { easyId, hardId }, tests.Select(test => test.Id));
                Assert.Equal(("Easy test", Difficulty.Easy, 3, 6), (tests[0].Title, tests[0].Difficulty, tests[0].QuestionCount, tests[0].MaxPoints));
                Assert.Equal(new[] { "Sequences", "Fractions" }, tests[0].Topics);
            }

            var html = await client.GetStringAsync("/Tests");
            Assert.Contains($"href=\"/Tests/{easyId}\"", html);
            Assert.Contains($"href=\"/Tests/{hardId}\"", html);
            Assert.Contains("Easy test", html);
            Assert.Contains("Sequences, Fractions", html);
            Assert.Contains("<dd>3</dd>", html);
            Assert.DoesNotContain("Draft test", html);
            Assert.DoesNotContain("Test without questions", html);
            Assert.DoesNotContain("secret", html, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Details_open_only_for_available_tests_and_hide_question_content()
        {
            var id = await AddTestAsync("Open test", isPublished: true, "Fractions");
            var draftId = await AddTestAsync("Draft test", isPublished: false, "Roots");
            var emptyId = await AddTestAsync("Test without questions", isPublished: true);

            var html = await client.GetStringAsync($"/Tests/{id}");

            Assert.Contains("Open test", html);
            Assert.Contains("Example description", html);
            Assert.Contains("Fractions", html);
            Assert.DoesNotContain("secret", html, StringComparison.OrdinalIgnoreCase);
            foreach (var unavailable in new[] { draftId, emptyId, Guid.NewGuid() })
            {
                using var response = await client.GetAsync($"/Tests/{unavailable}");
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            }
        }

        [Fact]
        public async Task Home_shows_up_to_three_available_tests_and_searches_the_catalogue()
        {
            Assert.DoesNotContain("Start with these tests", await client.GetStringAsync("/"));
            foreach (var name in new[] { "First", "Second", "Third", "Zeroth" })
            {
                await AddTestAsync(name, isPublished: true, $"{name} topic");
            }
            await AddTestAsync("Draft", isPublished: false, "Draft topic");

            var html = await client.GetStringAsync("/");

            Assert.Contains("action=\"/Tests\"", html);
            Assert.Contains(">First</a>", html);
            Assert.Contains(">Third</a>", html);
            Assert.DoesNotContain(">Zeroth</a>", html);
            Assert.DoesNotContain("Draft", html);
            Assert.DoesNotContain("secret", html, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Search_matches_part_of_the_title_without_case_and_treats_wildcards_as_text()
        {
            var algebra = await AddTestAsync("Advanced Algebra", isPublished: true, "Algebra");
            var fractions = await AddTestAsync("Обикновени дроби", isPublished: true, "Fractions");
            var percent = await AddTestAsync("Score 100% [A_1]", isPublished: true, "Percent");
            await AddTestAsync("Algebra draft", isPublished: false, "Draft");
            var all = new[] { algebra, fractions, percent }.Order().ToArray();

            Assert.Equal(all, await SearchAsync(null));
            Assert.Equal(all, await SearchAsync(" \t "));
            Assert.Equal(new[] { algebra }, await SearchAsync("  aLGEBRA "));
            Assert.Equal(new[] { fractions }, await SearchAsync("ДРОБИ"));
            Assert.Equal(new[] { percent }, await SearchAsync("%"));
            Assert.Equal(new[] { percent }, await SearchAsync("_"));
            Assert.Equal(new[] { percent }, await SearchAsync("[a"));
            Assert.Empty(await SearchAsync("' OR 1=1 --"));
            Assert.Empty(await SearchAsync(new string('a', QuestionContract.TestTitleMaxLength + 1)));
        }

        [Fact]
        public async Task Search_page_keeps_the_query_and_explains_when_nothing_matches()
        {
            await AddTestAsync("Easy equations", isPublished: true, "Equations");
            await AddTestAsync("Geometry", isPublished: true, "Geometry");

            var found = await client.GetStringAsync("/Tests?search=%20EQUA%20");
            Assert.Contains("value=\"EQUA\"", found);
            Assert.Contains("Easy equations", found);
            Assert.DoesNotContain(">Geometry</a>", found);

            var missing = await client.GetStringAsync("/Tests?search=%3Cb%3Enone");
            Assert.Contains("value=\"&lt;b&gt;none\"", missing);
            Assert.Contains("No tests match \"&lt;b&gt;none\"", missing);
            Assert.DoesNotContain("<b>none", missing);
            Assert.DoesNotContain("No tests available yet", missing);

            var blank = await client.GetStringAsync("/Tests?search=%20%20");
            Assert.Contains("Easy equations", blank);
            Assert.Contains(">Geometry</a>", blank);
            Assert.DoesNotContain("Show all tests", blank);
        }

        private async Task<Guid[]> SearchAsync(string? search)
        {
            await using var db = fixture.CreateContext();
            return (await new TestCatalogueService(db).ListAsync(search)).Select(test => test.Id).Order().ToArray();
        }

        private Task<Guid> AddTestAsync(string title, bool isPublished, params string[] topics) =>
            AddTestAsync(title, isPublished, Difficulty.Medium, topics);

        private async Task<Guid> AddTestAsync(string title, bool isPublished, Difficulty difficulty, params string[] topics)
        {
            await using var db = fixture.CreateContext();
            var test = new Test { Title = title, Description = "Example description", Difficulty = difficulty, IsPublished = isPublished };
            var topicsByName = topics.Distinct().ToDictionary(name => name, name => new Topic { Name = name });
            foreach (var name in topics)
            {
                test.Questions.Add(new TestQuestion
                {
                    Position = test.Questions.Count + 1,
                    Question = new Question
                    {
                        Topic = topicsByName[name],
                        Type = QuestionType.ShortText,
                        Text = "Secret question",
                        MaxPoints = 2,
                        AnswerConfig = """{"answers":["secret answer"]}""",
                        Hints = """["Secret hint"]""",
                        Solution = """["Secret solution"]"""
                    }
                });
            }
            db.Tests.Add(test);
            await db.SaveChangesAsync();
            return test.Id;
        }
    }
}
