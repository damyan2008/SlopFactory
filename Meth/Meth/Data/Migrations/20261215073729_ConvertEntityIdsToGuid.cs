using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Meth.Data.Migrations
{
    public partial class ConvertEntityIdsToGuid : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                -- Include retained references even when their original records have already been deleted.
                SELECT OldId, NEWID() AS NewId INTO #TopicIds FROM (SELECT Id AS OldId FROM Topics) source;
                SELECT OldId, NEWID() AS NewId INTO #TestIds FROM
                    (SELECT Id AS OldId FROM Tests UNION SELECT OriginalTestId FROM TestAttempts) source;
                SELECT OldId, NEWID() AS NewId INTO #QuestionIds FROM
                    (SELECT Id AS OldId FROM Questions UNION SELECT OriginalQuestionId FROM AttemptQuestions) source;
                SELECT OldId,
                    CASE WHEN ParsedId IS NOT NULL AND COUNT(*) OVER (PARTITION BY ParsedId) = 1
                        THEN ParsedId ELSE NEWID() END AS NewId
                INTO #UserIds FROM
                    (SELECT OldId, TRY_CONVERT(uniqueidentifier, OldId) AS ParsedId FROM
                        (SELECT Id AS OldId FROM AspNetUsers UNION SELECT StudentReference FROM TestAttempts) ids) source;
                SELECT Id AS OldId,
                    CASE WHEN TRY_CONVERT(uniqueidentifier, Id) IS NOT NULL
                              AND COUNT(*) OVER (PARTITION BY TRY_CONVERT(uniqueidentifier, Id)) = 1
                        THEN CONVERT(uniqueidentifier, Id) ELSE NEWID() END AS NewId
                INTO #RoleIds FROM AspNetRoles;
                
                CREATE TABLE #GuidTables (Name sysname NOT NULL PRIMARY KEY);
                INSERT INTO #GuidTables VALUES
                    (N'AspNetRoles'), (N'AspNetUsers'), (N'Topics'), (N'Tests'), (N'Questions'),
                    (N'TestQuestions'), (N'TestAttempts'), (N'AttemptQuestions'), (N'AttemptAnswers'),
                    (N'AspNetRoleClaims'), (N'AspNetUserClaims'), (N'AspNetUserLogins'),
                    (N'AspNetUserRoles'), (N'AspNetUserTokens');
                
                IF EXISTS (
                    SELECT 1 FROM sys.foreign_keys fk
                    JOIN sys.tables principal ON principal.object_id = fk.referenced_object_id
                    JOIN #GuidTables scope ON scope.Name = principal.name
                    LEFT JOIN #GuidTables dependent ON dependent.Name = OBJECT_NAME(fk.parent_object_id)
                    WHERE dependent.Name IS NULL)
                    THROW 51000, 'A table outside this migration references a converted key. Add its mapping before migrating.', 1;
                
                -- Release constraint names before creating the replacement tables.
                DECLARE @sql nvarchar(max) = N'';
                SELECT @sql += N'ALTER TABLE [dbo].' + QUOTENAME(OBJECT_NAME(fk.parent_object_id)) +
                    N' DROP CONSTRAINT ' + QUOTENAME(fk.name) + N';'
                FROM sys.foreign_keys fk JOIN #GuidTables scope ON scope.Name = OBJECT_NAME(fk.parent_object_id);
                EXEC sp_executesql @sql;
                SET @sql = N'';
                SELECT @sql += N'ALTER TABLE [dbo].' + QUOTENAME(OBJECT_NAME(o.parent_object_id)) +
                    N' DROP CONSTRAINT ' + QUOTENAME(o.name) + N';'
                FROM sys.objects o JOIN #GuidTables scope ON scope.Name = OBJECT_NAME(o.parent_object_id)
                WHERE o.type IN ('PK', 'UQ', 'C');
                EXEC sp_executesql @sql;
                
                DECLARE @table sysname, @renamed sysname;
                DECLARE tablesToRename CURSOR LOCAL FAST_FORWARD FOR SELECT Name FROM #GuidTables;
                OPEN tablesToRename;
                FETCH NEXT FROM tablesToRename INTO @table;
                WHILE @@FETCH_STATUS = 0
                BEGIN
                    SET @renamed = N'GuidLegacy_' + @table;
                    EXEC sp_rename @objname = @table, @newname = @renamed, @objtype = N'OBJECT';
                    FETCH NEXT FROM tablesToRename INTO @table;
                END;
                CLOSE tablesToRename;
                DEALLOCATE tablesToRename;
                """);

            migrationBuilder.Sql(
                """
                CREATE TABLE [AspNetRoles] (
                    [Id] uniqueidentifier NOT NULL,
                    [Name] nvarchar(256) NULL,
                    [NormalizedName] nvarchar(256) NULL,
                    [ConcurrencyStamp] nvarchar(max) NULL,
                    CONSTRAINT [PK_AspNetRoles] PRIMARY KEY ([Id])
                );
                
                
                CREATE TABLE [AspNetUsers] (
                    [Id] uniqueidentifier NOT NULL,
                    [UserName] nvarchar(256) NULL,
                    [NormalizedUserName] nvarchar(256) NULL,
                    [Email] nvarchar(256) NULL,
                    [NormalizedEmail] nvarchar(256) NULL,
                    [EmailConfirmed] bit NOT NULL,
                    [PasswordHash] nvarchar(max) NULL,
                    [SecurityStamp] nvarchar(max) NULL,
                    [ConcurrencyStamp] nvarchar(max) NULL,
                    [PhoneNumber] nvarchar(max) NULL,
                    [PhoneNumberConfirmed] bit NOT NULL,
                    [TwoFactorEnabled] bit NOT NULL,
                    [LockoutEnd] datetimeoffset NULL,
                    [LockoutEnabled] bit NOT NULL,
                    [AccessFailedCount] int NOT NULL,
                    CONSTRAINT [PK_AspNetUsers] PRIMARY KEY ([Id])
                );
                
                
                CREATE TABLE [Tests] (
                    [Id] uniqueidentifier NOT NULL,
                    [Title] nvarchar(200) NOT NULL,
                    [Description] nvarchar(2000) NULL,
                    [Difficulty] int NOT NULL,
                    [IsPublished] bit NOT NULL,
                    [CreatedAtUtc] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
                    CONSTRAINT [PK_Tests] PRIMARY KEY ([Id]),
                    CONSTRAINT [CK_Tests_Difficulty] CHECK ([Difficulty] BETWEEN 1 AND 3),
                    CONSTRAINT [CK_Tests_Title_NotBlank] CHECK (LEN([Title]) > 0)
                );
                
                
                CREATE TABLE [Topics] (
                    [Id] uniqueidentifier NOT NULL,
                    [Name] nvarchar(100) NOT NULL,
                    CONSTRAINT [PK_Topics] PRIMARY KEY ([Id]),
                    CONSTRAINT [CK_Topics_Name_NotBlank] CHECK (LEN([Name]) > 0)
                );
                
                
                CREATE TABLE [AspNetRoleClaims] (
                    [Id] uniqueidentifier NOT NULL,
                    [RoleId] uniqueidentifier NOT NULL,
                    [ClaimType] nvarchar(max) NULL,
                    [ClaimValue] nvarchar(max) NULL,
                    CONSTRAINT [PK_AspNetRoleClaims] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_AspNetRoleClaims_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE
                );
                
                
                CREATE TABLE [AspNetUserClaims] (
                    [Id] uniqueidentifier NOT NULL,
                    [UserId] uniqueidentifier NOT NULL,
                    [ClaimType] nvarchar(max) NULL,
                    [ClaimValue] nvarchar(max) NULL,
                    CONSTRAINT [PK_AspNetUserClaims] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_AspNetUserClaims_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
                );
                
                
                CREATE TABLE [AspNetUserLogins] (
                    [LoginProvider] nvarchar(128) NOT NULL,
                    [ProviderKey] nvarchar(128) NOT NULL,
                    [ProviderDisplayName] nvarchar(max) NULL,
                    [UserId] uniqueidentifier NOT NULL,
                    CONSTRAINT [PK_AspNetUserLogins] PRIMARY KEY ([LoginProvider], [ProviderKey]),
                    CONSTRAINT [FK_AspNetUserLogins_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
                );
                
                
                CREATE TABLE [AspNetUserRoles] (
                    [UserId] uniqueidentifier NOT NULL,
                    [RoleId] uniqueidentifier NOT NULL,
                    CONSTRAINT [PK_AspNetUserRoles] PRIMARY KEY ([UserId], [RoleId]),
                    CONSTRAINT [FK_AspNetUserRoles_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_AspNetUserRoles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
                );
                
                
                CREATE TABLE [AspNetUserTokens] (
                    [UserId] uniqueidentifier NOT NULL,
                    [LoginProvider] nvarchar(128) NOT NULL,
                    [Name] nvarchar(128) NOT NULL,
                    [Value] nvarchar(max) NULL,
                    CONSTRAINT [PK_AspNetUserTokens] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
                    CONSTRAINT [FK_AspNetUserTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
                );
                
                
                CREATE TABLE [TestAttempts] (
                    [Id] uniqueidentifier NOT NULL,
                    [StudentId] uniqueidentifier NULL,
                    [StudentReference] uniqueidentifier NOT NULL,
                    [TestId] uniqueidentifier NULL,
                    [OriginalTestId] uniqueidentifier NOT NULL,
                    [Title] nvarchar(200) NOT NULL,
                    [Description] nvarchar(2000) NULL,
                    [Difficulty] int NOT NULL,
                    [StartedAtUtc] datetime2 NOT NULL,
                    [CompletedAtUtc] datetime2 NULL,
                    [State] nvarchar(20) NOT NULL,
                    [TotalPoints] int NULL,
                    [MaxPoints] int NOT NULL,
                    [QuestionCount] int NOT NULL,
                    [Revision] uniqueidentifier NOT NULL,
                    CONSTRAINT [PK_TestAttempts] PRIMARY KEY ([Id]),
                    CONSTRAINT [CK_TestAttempts_Content] CHECK (LEN([Title]) > 0 AND [QuestionCount] > 0 AND [MaxPoints] >= [QuestionCount] AND [Difficulty] BETWEEN 1 AND 3),
                    CONSTRAINT [CK_TestAttempts_State] CHECK (([State] = N'Active' AND [CompletedAtUtc] IS NULL AND [TotalPoints] IS NULL) OR ([State] = N'Finalized' AND [CompletedAtUtc] IS NOT NULL AND [CompletedAtUtc] >= [StartedAtUtc] AND [TotalPoints] IS NOT NULL AND [TotalPoints] BETWEEN 0 AND [MaxPoints])),
                    CONSTRAINT [FK_TestAttempts_AspNetUsers_StudentId] FOREIGN KEY ([StudentId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE SET NULL,
                    CONSTRAINT [FK_TestAttempts_Tests_TestId] FOREIGN KEY ([TestId]) REFERENCES [Tests] ([Id]) ON DELETE SET NULL
                );
                
                
                CREATE TABLE [Questions] (
                    [Id] uniqueidentifier NOT NULL,
                    [TopicId] uniqueidentifier NOT NULL,
                    [Type] nvarchar(20) NOT NULL,
                    [Text] nvarchar(2000) NOT NULL,
                    [Difficulty] int NOT NULL,
                    [MaxPoints] int NOT NULL,
                    [AnswerConfig] nvarchar(max) NOT NULL,
                    [Hints] nvarchar(max) NOT NULL DEFAULT N'[]',
                    [Solution] nvarchar(max) NOT NULL,
                    [ContractVersion] smallint NOT NULL DEFAULT CAST(1 AS smallint),
                    CONSTRAINT [PK_Questions] PRIMARY KEY ([Id]),
                    CONSTRAINT [CK_Questions_AnswerConfig_Json] CHECK (CASE WHEN ISJSON([AnswerConfig]) <> 1 THEN 0 WHEN LEFT(LTRIM([AnswerConfig]), 1) <> N'{' THEN 0 ELSE 1 END = 1),
                    CONSTRAINT [CK_Questions_ContractVersion] CHECK ([ContractVersion] >= 1),
                    CONSTRAINT [CK_Questions_Difficulty] CHECK ([Difficulty] BETWEEN 1 AND 3),
                    CONSTRAINT [CK_Questions_Hints_Json] CHECK (CASE WHEN ISJSON([Hints]) <> 1 THEN 0 WHEN LEFT(LTRIM([Hints]), 1) <> N'[' THEN 0 WHEN JSON_VALUE([Hints], '$[3]') IS NOT NULL THEN 0 ELSE 1 END = 1),
                    CONSTRAINT [CK_Questions_MaxPoints] CHECK ([MaxPoints] BETWEEN 1 AND 20),
                    CONSTRAINT [CK_Questions_Solution_Json] CHECK (CASE WHEN ISJSON([Solution]) <> 1 THEN 0 WHEN LEFT(LTRIM([Solution]), 1) <> N'[' THEN 0 WHEN JSON_VALUE([Solution], '$[0]') IS NULL THEN 0 WHEN JSON_VALUE([Solution], '$[10]') IS NOT NULL THEN 0 ELSE 1 END = 1),
                    CONSTRAINT [CK_Questions_Text_NotBlank] CHECK (LEN([Text]) > 0),
                    CONSTRAINT [CK_Questions_Type] CHECK ([Type] IN (N'SingleChoice', N'Numeric', N'ShortText')),
                    CONSTRAINT [FK_Questions_Topics_TopicId] FOREIGN KEY ([TopicId]) REFERENCES [Topics] ([Id]) ON DELETE NO ACTION
                );
                
                
                CREATE TABLE [AttemptQuestions] (
                    [Id] uniqueidentifier NOT NULL,
                    [AttemptId] uniqueidentifier NOT NULL,
                    [QuestionId] uniqueidentifier NULL,
                    [OriginalQuestionId] uniqueidentifier NOT NULL,
                    [Position] int NOT NULL,
                    [Type] nvarchar(20) NOT NULL,
                    [Text] nvarchar(2000) NOT NULL,
                    [TopicName] nvarchar(100) NOT NULL,
                    [Difficulty] int NOT NULL,
                    [MaxPoints] int NOT NULL,
                    [AnswerConfig] nvarchar(max) NOT NULL,
                    [Hints] nvarchar(max) NOT NULL,
                    [Solution] nvarchar(max) NOT NULL,
                    [ContractVersion] smallint NOT NULL,
                    CONSTRAINT [PK_AttemptQuestions] PRIMARY KEY ([Id]),
                    CONSTRAINT [CK_AttemptQuestions_Content] CHECK ([Position] >= 1 AND [MaxPoints] BETWEEN 1 AND 20 AND [Difficulty] BETWEEN 1 AND 3 AND [ContractVersion] >= 1 AND LEN([Text]) > 0 AND LEN([TopicName]) > 0),
                    CONSTRAINT [CK_AttemptQuestions_Json] CHECK (ISJSON([AnswerConfig]) = 1 AND LEFT(LTRIM([AnswerConfig]), 1) = N'{' AND ISJSON([Hints]) = 1 AND LEFT(LTRIM([Hints]), 1) = N'[' AND ISJSON([Solution]) = 1 AND LEFT(LTRIM([Solution]), 1) = N'['),
                    CONSTRAINT [CK_AttemptQuestions_Type] CHECK ([Type] IN (N'SingleChoice', N'Numeric', N'ShortText')),
                    CONSTRAINT [FK_AttemptQuestions_Questions_QuestionId] FOREIGN KEY ([QuestionId]) REFERENCES [Questions] ([Id]) ON DELETE SET NULL,
                    CONSTRAINT [FK_AttemptQuestions_TestAttempts_AttemptId] FOREIGN KEY ([AttemptId]) REFERENCES [TestAttempts] ([Id]) ON DELETE CASCADE
                );
                
                
                CREATE TABLE [TestQuestions] (
                    [TestId] uniqueidentifier NOT NULL,
                    [QuestionId] uniqueidentifier NOT NULL,
                    [Position] int NOT NULL,
                    CONSTRAINT [PK_TestQuestions] PRIMARY KEY ([TestId], [QuestionId]),
                    CONSTRAINT [CK_TestQuestions_Position] CHECK ([Position] >= 1),
                    CONSTRAINT [FK_TestQuestions_Questions_QuestionId] FOREIGN KEY ([QuestionId]) REFERENCES [Questions] ([Id]) ON DELETE NO ACTION,
                    CONSTRAINT [FK_TestQuestions_Tests_TestId] FOREIGN KEY ([TestId]) REFERENCES [Tests] ([Id]) ON DELETE CASCADE
                );
                
                
                CREATE TABLE [AttemptAnswers] (
                    [AttemptQuestionId] uniqueidentifier NOT NULL,
                    [SubmittedAnswer] nvarchar(200) NULL,
                    [PointsAwarded] int NULL,
                    CONSTRAINT [PK_AttemptAnswers] PRIMARY KEY ([AttemptQuestionId]),
                    CONSTRAINT [CK_AttemptAnswers_NotBlank] CHECK ([SubmittedAnswer] IS NULL OR LEN([SubmittedAnswer]) > 0),
                    CONSTRAINT [CK_AttemptAnswers_Points] CHECK (([PointsAwarded] IS NULL OR [PointsAwarded] BETWEEN 0 AND 20) AND ([SubmittedAnswer] IS NOT NULL OR [PointsAwarded] IS NULL OR [PointsAwarded] = 0)),
                    CONSTRAINT [FK_AttemptAnswers_AttemptQuestions_AttemptQuestionId] FOREIGN KEY ([AttemptQuestionId]) REFERENCES [AttemptQuestions] ([Id]) ON DELETE CASCADE
                );
                
                
                CREATE INDEX [IX_AspNetRoleClaims_RoleId] ON [AspNetRoleClaims] ([RoleId]);
                
                
                CREATE UNIQUE INDEX [RoleNameIndex] ON [AspNetRoles] ([NormalizedName]) WHERE [NormalizedName] IS NOT NULL;
                
                
                CREATE INDEX [IX_AspNetUserClaims_UserId] ON [AspNetUserClaims] ([UserId]);
                
                
                CREATE INDEX [IX_AspNetUserLogins_UserId] ON [AspNetUserLogins] ([UserId]);
                
                
                CREATE INDEX [IX_AspNetUserRoles_RoleId] ON [AspNetUserRoles] ([RoleId]);
                
                
                CREATE INDEX [EmailIndex] ON [AspNetUsers] ([NormalizedEmail]);
                
                
                CREATE UNIQUE INDEX [UserNameIndex] ON [AspNetUsers] ([NormalizedUserName]) WHERE [NormalizedUserName] IS NOT NULL;
                
                
                CREATE UNIQUE INDEX [IX_AttemptQuestions_AttemptId_OriginalQuestionId] ON [AttemptQuestions] ([AttemptId], [OriginalQuestionId]);
                
                
                CREATE UNIQUE INDEX [IX_AttemptQuestions_AttemptId_Position] ON [AttemptQuestions] ([AttemptId], [Position]);
                
                
                CREATE INDEX [IX_AttemptQuestions_QuestionId] ON [AttemptQuestions] ([QuestionId]);
                
                
                CREATE INDEX [IX_Questions_TopicId_Difficulty] ON [Questions] ([TopicId], [Difficulty]);
                
                
                CREATE INDEX [IX_TestAttempts_OriginalTestId] ON [TestAttempts] ([OriginalTestId]);
                
                
                CREATE INDEX [IX_TestAttempts_StudentId_CompletedAtUtc] ON [TestAttempts] ([StudentId], [CompletedAtUtc]);
                
                
                CREATE INDEX [IX_TestAttempts_TestId] ON [TestAttempts] ([TestId]);
                
                
                CREATE INDEX [IX_TestQuestions_QuestionId] ON [TestQuestions] ([QuestionId]);
                
                
                CREATE UNIQUE INDEX [IX_TestQuestions_TestId_Position] ON [TestQuestions] ([TestId], [Position]);
                
                
                CREATE INDEX [IX_Tests_IsPublished_Difficulty] ON [Tests] ([IsPublished], [Difficulty]);
                
                
                CREATE UNIQUE INDEX [IX_Topics_Name] ON [Topics] ([Name]);
                """);

            migrationBuilder.Sql(
                """
                -- Copy all content and credentials, replacing every relationship through its mapping.
                INSERT INTO [AspNetRoles] ([Id], [Name], [NormalizedName], [ConcurrencyStamp])
                SELECT mapId.NewId, source.[Name], source.[NormalizedName], source.[ConcurrencyStamp]
                FROM [GuidLegacy_AspNetRoles] source
                JOIN #RoleIds mapId ON mapId.OldId = source.[Id];
                
                INSERT INTO [AspNetUsers] ([Id], [UserName], [NormalizedUserName], [Email], [NormalizedEmail], [EmailConfirmed], [PasswordHash], [SecurityStamp], [ConcurrencyStamp], [PhoneNumber], [PhoneNumberConfirmed], [TwoFactorEnabled], [LockoutEnd], [LockoutEnabled], [AccessFailedCount])
                SELECT mapId.NewId, source.[UserName], source.[NormalizedUserName], source.[Email], source.[NormalizedEmail], source.[EmailConfirmed], source.[PasswordHash], source.[SecurityStamp], source.[ConcurrencyStamp], source.[PhoneNumber], source.[PhoneNumberConfirmed], source.[TwoFactorEnabled], source.[LockoutEnd], source.[LockoutEnabled], source.[AccessFailedCount]
                FROM [GuidLegacy_AspNetUsers] source
                JOIN #UserIds mapId ON mapId.OldId = source.[Id];
                
                INSERT INTO [Tests] ([Id], [Title], [Description], [Difficulty], [IsPublished], [CreatedAtUtc])
                SELECT mapId.NewId, source.[Title], source.[Description], source.[Difficulty], source.[IsPublished], source.[CreatedAtUtc]
                FROM [GuidLegacy_Tests] source
                JOIN #TestIds mapId ON mapId.OldId = source.[Id];
                
                INSERT INTO [Topics] ([Id], [Name])
                SELECT mapId.NewId, source.[Name]
                FROM [GuidLegacy_Topics] source
                JOIN #TopicIds mapId ON mapId.OldId = source.[Id];
                
                INSERT INTO [AspNetRoleClaims] ([Id], [RoleId], [ClaimType], [ClaimValue])
                SELECT NEWID(), mapRoleId.NewId, source.[ClaimType], source.[ClaimValue]
                FROM [GuidLegacy_AspNetRoleClaims] source
                JOIN #RoleIds mapRoleId ON mapRoleId.OldId = source.[RoleId];
                
                INSERT INTO [AspNetUserClaims] ([Id], [UserId], [ClaimType], [ClaimValue])
                SELECT NEWID(), mapUserId.NewId, source.[ClaimType], source.[ClaimValue]
                FROM [GuidLegacy_AspNetUserClaims] source
                JOIN #UserIds mapUserId ON mapUserId.OldId = source.[UserId];
                
                INSERT INTO [AspNetUserLogins] ([LoginProvider], [ProviderKey], [ProviderDisplayName], [UserId])
                SELECT source.[LoginProvider], source.[ProviderKey], source.[ProviderDisplayName], mapUserId.NewId
                FROM [GuidLegacy_AspNetUserLogins] source
                JOIN #UserIds mapUserId ON mapUserId.OldId = source.[UserId];
                
                INSERT INTO [AspNetUserRoles] ([UserId], [RoleId])
                SELECT mapUserId.NewId, mapRoleId.NewId
                FROM [GuidLegacy_AspNetUserRoles] source
                JOIN #UserIds mapUserId ON mapUserId.OldId = source.[UserId]
                JOIN #RoleIds mapRoleId ON mapRoleId.OldId = source.[RoleId];
                
                INSERT INTO [AspNetUserTokens] ([UserId], [LoginProvider], [Name], [Value])
                SELECT mapUserId.NewId, source.[LoginProvider], source.[Name], source.[Value]
                FROM [GuidLegacy_AspNetUserTokens] source
                JOIN #UserIds mapUserId ON mapUserId.OldId = source.[UserId];
                
                INSERT INTO [TestAttempts] ([Id], [StudentId], [StudentReference], [TestId], [OriginalTestId], [Title], [Description], [Difficulty], [StartedAtUtc], [CompletedAtUtc], [State], [TotalPoints], [MaxPoints], [QuestionCount], [Revision])
                SELECT source.[Id], mapStudentId.NewId, mapStudentReference.NewId, mapTestId.NewId, mapOriginalTestId.NewId, source.[Title], source.[Description], source.[Difficulty], source.[StartedAtUtc], source.[CompletedAtUtc], source.[State], source.[TotalPoints], source.[MaxPoints], source.[QuestionCount], source.[Revision]
                FROM [GuidLegacy_TestAttempts] source
                LEFT JOIN #UserIds mapStudentId ON mapStudentId.OldId = source.[StudentId]
                JOIN #UserIds mapStudentReference ON mapStudentReference.OldId = source.[StudentReference]
                LEFT JOIN #TestIds mapTestId ON mapTestId.OldId = source.[TestId]
                JOIN #TestIds mapOriginalTestId ON mapOriginalTestId.OldId = source.[OriginalTestId];
                
                INSERT INTO [Questions] ([Id], [TopicId], [Type], [Text], [Difficulty], [MaxPoints], [AnswerConfig], [Hints], [Solution], [ContractVersion])
                SELECT mapId.NewId, mapTopicId.NewId, source.[Type], source.[Text], source.[Difficulty], source.[MaxPoints], source.[AnswerConfig], source.[Hints], source.[Solution], source.[ContractVersion]
                FROM [GuidLegacy_Questions] source
                JOIN #QuestionIds mapId ON mapId.OldId = source.[Id]
                JOIN #TopicIds mapTopicId ON mapTopicId.OldId = source.[TopicId];
                
                INSERT INTO [AttemptQuestions] ([Id], [AttemptId], [QuestionId], [OriginalQuestionId], [Position], [Type], [Text], [TopicName], [Difficulty], [MaxPoints], [AnswerConfig], [Hints], [Solution], [ContractVersion])
                SELECT source.[Id], source.[AttemptId], mapQuestionId.NewId, mapOriginalQuestionId.NewId, source.[Position], source.[Type], source.[Text], source.[TopicName], source.[Difficulty], source.[MaxPoints], source.[AnswerConfig], source.[Hints], source.[Solution], source.[ContractVersion]
                FROM [GuidLegacy_AttemptQuestions] source
                LEFT JOIN #QuestionIds mapQuestionId ON mapQuestionId.OldId = source.[QuestionId]
                JOIN #QuestionIds mapOriginalQuestionId ON mapOriginalQuestionId.OldId = source.[OriginalQuestionId];
                
                INSERT INTO [TestQuestions] ([TestId], [QuestionId], [Position])
                SELECT mapTestId.NewId, mapQuestionId.NewId, source.[Position]
                FROM [GuidLegacy_TestQuestions] source
                JOIN #TestIds mapTestId ON mapTestId.OldId = source.[TestId]
                JOIN #QuestionIds mapQuestionId ON mapQuestionId.OldId = source.[QuestionId];
                
                INSERT INTO [AttemptAnswers] ([AttemptQuestionId], [SubmittedAnswer], [PointsAwarded])
                SELECT source.[AttemptQuestionId], source.[SubmittedAnswer], source.[PointsAwarded]
                FROM [GuidLegacy_AttemptAnswers] source;
                """);

            migrationBuilder.Sql(
                """
                -- Abort the transaction if a missing mapping caused any rows to be omitted.
                DECLARE @table sysname, @sql nvarchar(max);
                DECLARE copiedTables CURSOR LOCAL FAST_FORWARD FOR SELECT Name FROM #GuidTables;
                OPEN copiedTables;
                FETCH NEXT FROM copiedTables INTO @table;
                WHILE @@FETCH_STATUS = 0
                BEGIN
                    SET @sql = N'IF (SELECT COUNT_BIG(*) FROM [dbo].' + QUOTENAME(@table) +
                        N') <> (SELECT COUNT_BIG(*) FROM [dbo].' + QUOTENAME(N'GuidLegacy_' + @table) +
                        N') THROW 51000, ''Row counts differ after GUID conversion.'', 1;';
                    EXEC sp_executesql @sql;
                    FETCH NEXT FROM copiedTables INTO @table;
                END;
                CLOSE copiedTables;
                DEALLOCATE copiedTables;
                SET @sql = N'';
                SELECT @sql += N'DROP TABLE [dbo].' + QUOTENAME(N'GuidLegacy_' + Name) + N';' FROM #GuidTables;
                EXEC sp_executesql @sql;
                DROP TABLE #GuidTables, #TopicIds, #TestIds, #QuestionIds, #UserIds, #RoleIds;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("GUID keys cannot be converted back to the original integer keys. Restore the pre-migration database backup to roll back.");
        }
    }
}