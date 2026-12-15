# Example content

`ExampleContent.json` holds the example topics, questions, and tests. It includes the samples
from `docs/question-grading-contract.md` §9 and covers every question type and difficulty.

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

## Run it again

The command is safe to repeat. Records are matched by `id`, never by name or text.

| Situation | Result |
| --- | --- |
| The file has not changed | Nothing is added or duplicated. |
| An item in the file has changed | The existing row is updated. Question order is updated to match the file. |
| An example row was edited in the database | The edit is replaced with the content of the file. |
| Some example rows are missing | They are added again with the same `id`. |
| An item was removed from the file | Its row stays in the database. A question removed from `questionIds` is only unlinked from that test. |
| Another topic already uses an example topic name | The command stops with an error. Rename that topic first. |

Everything is saved in one transaction, so a failed run changes nothing and can be repeated.

Attempts keep their own copy of the questions, so active and submitted attempts, answers, and
scores do not change. Only attempts started after seeding use the new content.

## Change the dataset

- Keep the `id` of an existing topic, question, or test. Give each new item a new GUID.
- The order of `questionIds` is the question order in the test.
- Questions must follow the grading contract. Invalid content is rejected and nothing is saved.
- The last solution step must state the answer. `ExampleContentTests` checks this and the rest of the file.
