using System.Text.Json;
using System.Text.Json.Serialization;
using Meth.Models;

namespace Meth.Data.Seeding
{
    /// <summary>The example dataset in ExampleContent.json.</summary>
    internal sealed record ExampleContent(
        IReadOnlyList<ExampleTopic> Topics,
        IReadOnlyList<ExampleQuestion> Questions,
        IReadOnlyList<ExampleTest> Tests)
    {
        private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = true
        };

        public static ExampleContent Load()
        {
            using var stream = typeof(ExampleContent).Assembly
                .GetManifestResourceStream(typeof(ExampleContent), "ExampleContent.json")!;
            return JsonSerializer.Deserialize<ExampleContent>(stream, Options)!;
        }
    }

    internal sealed record ExampleTopic(Guid Id, string Name);

    internal sealed record ExampleQuestion(
        Guid Id,
        Guid TopicId,
        QuestionType Type,
        string Text,
        Difficulty Difficulty,
        int MaxPoints,
        JsonElement AnswerConfig,
        IReadOnlyList<string> Hints,
        IReadOnlyList<string> Solution);

    /// <summary>The order of QuestionIds is the order of the questions in the test.</summary>
    internal sealed record ExampleTest(
        Guid Id,
        string Title,
        string? Description,
        Difficulty Difficulty,
        bool IsPublished,
        IReadOnlyList<Guid> QuestionIds);
}
