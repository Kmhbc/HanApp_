using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IskoFind.Migrations
{
    /// <inheritdoc />
    public partial class AddConversationUniqueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Safely reconcile any existing duplicate (ItemId, InitiatorId) conversations before
            // enforcing the unique index so historical messages, participants, and claims are preserved.
            migrationBuilder.Sql(@"
IF EXISTS (
    SELECT 1
    FROM [Conversations]
    GROUP BY [ItemId], [InitiatorId]
    HAVING COUNT(*) > 1
)
BEGIN
    CREATE TABLE #DupConvMap (
        [DupConversationId] INT NOT NULL PRIMARY KEY,
        [KeepConversationId] INT NOT NULL
    );

    ;WITH Ranked AS (
        SELECT
            [ConversationId],
            [ItemId],
            [InitiatorId],
            FIRST_VALUE([ConversationId]) OVER (
                PARTITION BY [ItemId], [InitiatorId]
                ORDER BY
                    CASE [HandoverStatus]
                        WHEN 'Completed' THEN 0
                        WHEN 'Verified' THEN 1
                        ELSE 2
                    END,
                    [ConversationId] ASC
            ) AS [KeepConversationId]
        FROM [Conversations]
    )
    INSERT INTO #DupConvMap ([DupConversationId], [KeepConversationId])
    SELECT [ConversationId], [KeepConversationId]
    FROM Ranked
    WHERE [ConversationId] <> [KeepConversationId];

    UPDATE m
    SET m.[ConversationId] = d.[KeepConversationId]
    FROM [Messages] m
    INNER JOIN #DupConvMap d ON m.[ConversationId] = d.[DupConversationId];

    UPDATE c
    SET c.[ConversationId] = d.[KeepConversationId]
    FROM [Claims] c
    INNER JOIN #DupConvMap d ON c.[ConversationId] = d.[DupConversationId];

    UPDATE n
    SET n.[ReferenceId] = d.[KeepConversationId]
    FROM [Notifications] n
    INNER JOIN #DupConvMap d ON n.[ReferenceId] = d.[DupConversationId]
    WHERE n.[ReferenceType] = 'Conversation';

    INSERT INTO [ConversationParticipants] ([ConversationId], [UserId], [JoinedAt], [LastReadAt], [HasUnread])
    SELECT d.[KeepConversationId], cp.[UserId], MIN(cp.[JoinedAt]), MAX(cp.[LastReadAt]), MAX(CAST(cp.[HasUnread] AS INT))
    FROM [ConversationParticipants] cp
    INNER JOIN #DupConvMap d ON cp.[ConversationId] = d.[DupConversationId]
    WHERE NOT EXISTS (
        SELECT 1
        FROM [ConversationParticipants] existing
        WHERE existing.[ConversationId] = d.[KeepConversationId]
          AND existing.[UserId] = cp.[UserId]
    )
    GROUP BY d.[KeepConversationId], cp.[UserId];

    DELETE cp
    FROM [ConversationParticipants] cp
    INNER JOIN #DupConvMap d ON cp.[ConversationId] = d.[DupConversationId];

    UPDATE k
    SET
        k.[IdConfirmedByPoster] = CASE WHEN EXISTS (
            SELECT 1 FROM [Conversations] src
            INNER JOIN #DupConvMap d ON src.[ConversationId] = d.[DupConversationId]
            WHERE d.[KeepConversationId] = k.[ConversationId] AND src.[IdConfirmedByPoster] = 1
        ) THEN 1 ELSE k.[IdConfirmedByPoster] END,
        k.[IsDisputed] = CASE WHEN EXISTS (
            SELECT 1 FROM [Conversations] src
            INNER JOIN #DupConvMap d ON src.[ConversationId] = d.[DupConversationId]
            WHERE d.[KeepConversationId] = k.[ConversationId] AND src.[IsDisputed] = 1
        ) THEN 1 ELSE k.[IsDisputed] END
    FROM [Conversations] k
    WHERE k.[ConversationId] IN (SELECT DISTINCT [KeepConversationId] FROM #DupConvMap);

    DELETE c
    FROM [Conversations] c
    INNER JOIN #DupConvMap d ON c.[ConversationId] = d.[DupConversationId];

    DROP TABLE #DupConvMap;
END
");

            migrationBuilder.DropIndex(
                name: "IX_Conversations_ItemId",
                table: "Conversations");

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_ItemId_InitiatorId",
                table: "Conversations",
                columns: new[] { "ItemId", "InitiatorId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Conversations_ItemId_InitiatorId",
                table: "Conversations");

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_ItemId",
                table: "Conversations",
                column: "ItemId");
        }
    }
}
