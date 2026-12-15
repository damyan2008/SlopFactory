# Identity roles and access policy

This is the implementation reference for issue #22 and the setup instructions for #23, #24, and #25.
The role names are Student, Parent, Teacher, and Admin.

## Student and teacher visibility

Public registration assigns Student on the server. Account creation and Student membership
commit together before confirmation messages or sign-in. Posted role values have no effect.
The application creates missing roles during startup, after database migrations have been applied.

Teachers can review students in their assigned classes. Admins create and remove classes,
assign teachers to classes, and add or remove students from classes. A class can have several
teachers, and a student can belong to several classes. A teacher sees the union of students
in their currently assigned classes. Teacher membership alone grants no student visibility.

Student and teacher roles can coexist. Students may access their own account and attempts.
Only the attempt owner may save or submit an active attempt. Teacher review permits reading
submitted attempts and their stored results. It grants no ability to change submitted answers
or scores. Admins may inspect all accounts and submitted results and manage role and class
assignments. Parent membership alone grants no access to another account's records.

Admins or existing teachers may authorize granting Teacher access, as specified in the
repository README. The maintenance command below is executed by a trusted server operator.
Admin access is granted by an existing admin, with the initial admin provisioned separately.

### Request rules for issue #25

| Caller | Student directory and another student's profile | Submitted attempt | Save or submit an active attempt |
| --- | --- | --- | --- |
| Signed out | Denied | Denied | Denied |
| Student | Own account only | Own attempts only | Own attempts only |
| Teacher | Students in assigned classes | Attempts of students in assigned classes | Own attempts only when also Student |
| Admin | All accounts | All submitted attempts | Own attempts only when also Student |
| Parent only | Own account only | Denied | Denied |

Saved student records require authentication. Guest practice described in the README
does not grant access to persisted accounts or attempts.

Every directory query, profile request, attempt URL, and partial handler must check current
assignments on the server. Restricted students must be excluded from list counts and search.
Removing a teacher or student from a class takes effect on the next request, including an
old direct link, unless another current class assignment still grants visibility.
An unassigned student retains access to their own work and is visible to admins.

The persistence required by #25 consists of Class, TeacherClass, and StudentClass records,
with unique teacher/class and student/class pairs and foreign keys to Identity users.
The shared authorization checks must also use the attempt owner from #20.

### Examples

Teacher A teaches Class A containing Student A. Teacher B teaches Class B containing
Student B.

| Request | Outcome |
| --- | --- |
| Teacher A opens Student A's profile or submitted attempt URL | Allow |
| Teacher A opens Student B's profile or submitted attempt URL | Deny |
| Teacher B opens Student A's submitted attempt URL | Deny |
| Student A opens Student B's submitted attempt URL | Deny |
| Student A saves their own active attempt | Allow |
| Teacher A posts an answer to Student A's active attempt | Deny |
| Guest opens either student's saved profile or attempt | Deny |
| Admin opens either student's submitted attempt | Allow |
| Teacher A opens the same link after losing Class A access | Deny |

If both teachers are assigned Class A, both can review Student A's submitted work.
If Student A joins Class B, Teacher B also gains review access. Removing one shared
assignment revokes access only when no other assignment connects that teacher and student.

## Database setup

Run these commands from the solution directory. Set ASPNETCORE_ENVIRONMENT to Development
to use the configured local database, or supply ConnectionStrings__DefaultConnection.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project Meth
dotnet run --project Meth --launch-profile https
```

Role setup uses the existing Identity tables and preserves existing role memberships.
Class persistence and server enforcement are implemented by issue #25.

## Server integration for issue #25

The scoped services are registered in Program. Razor handlers pass their authenticated
`User` principal to these services. Ownership comes from that principal and the persisted
attempt, and class visibility comes from current database memberships.

- `StudentAccessService.VisibleStudents(User)` scopes directory results and counts.
- `ReadableProfiles(User)` permits the caller's own profile, assigned students for teachers,
  and all accounts for admins.
- `ReadableAttempts(User)` permits Student owners to read their attempts and permits teachers
  and admins to review eligible submitted work.
- `EditableAttempts(User)` scopes write operations to Student owners of active attempts.
- `AttemptService.CreateAsync(User, testId, startedAtUtc)` creates an owned snapshot from a
  published test. `LoadAsync(User, attemptId)` loads an authorized untracked read model.
- `AttemptService.SaveAnswerAsync(User, attemptId, questionId, answer)` saves an owner-scoped
  draft in a transaction. Foreign question IDs and finalized attempts are rejected.
- `ClassAssignmentService.CreateAsync`, `SetTeacherAsync`, `SetStudentAsync`, and `DeleteAsync`
  require a current Admin membership. Set operations accept an `assigned` flag and are
  repeatable. New assignments require the target Teacher or Student role respectively.

Handlers project scoped profile and directory queries into view models before rendering.
Missing or inaccessible resources are handled as not found. A denied privileged operation
is handled as forbidden, with authentication challenges for guests.
Read queries are untracked. Role and assignment predicates execute in the database on every
request, including when a cookie still carries a revoked role.

Teachers review finalized work. Admins can also review retained finalized attempts whose
student account was deleted. Live Student ownership is required for editing active work.
Individual account changes continue through Identity's authenticated account-management flow,
which resolves the account from the principal.

## Provision a teacher

Register the account first, then run this command on the server using its database configuration.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project Meth --no-launch-profile -- --provision-teacher teacher@example.com
```

The command grants Teacher to the account matching the email address, ignoring case and
surrounding whitespace. It preserves existing memberships and credentials. Running it again
reports that Teacher access already exists. Missing, invalid, or ambiguous email addresses
produce an error and a nonzero exit code. The user must sign in again to refresh role claims.
The account still needs email confirmation if its current sign-in settings require it.

## Provision the first admin

Set IdentityBootstrap:AdminEmail and IdentityBootstrap:AdminPassword through development
User Secrets or the corresponding environment variables. Then run the existing command.

```powershell
dotnet run --project Meth --no-launch-profile -- --provision-admin
```

The command creates a confirmed admin account. Repeating it validates the existing admin
against the configured credentials.
