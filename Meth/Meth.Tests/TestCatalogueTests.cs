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
