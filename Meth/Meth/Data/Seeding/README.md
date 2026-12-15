# Example content

`ExampleContent.json` holds the example topics, questions, and tests. Its questions are the
samples from `docs/question-grading-contract.md` §9.

## Seed the database

Run these commands from the solution directory.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project Meth
dotnet run --project Meth --no-launch-profile -- --seed-examples
```

Seeding runs only through this command, never during normal startup. It does not create
accounts, roles, or attempts. For a demo server, set ConnectionStrings__DefaultConnection
instead of ASPNETCORE_ENVIRONMENT.

Running it again restores the example rows to match the file, including edits made to them in
the database. Other content and existing attempts are not changed.

## Change the dataset

- Keep the `id` of an existing topic, question, or test. Give each new item a new GUID.
- The order of `questionIds` is the question order in the test.
- Removing an item from the file does not delete it from databases that were already seeded.
- Questions must follow the grading contract. Invalid content is rejected and nothing is saved.
