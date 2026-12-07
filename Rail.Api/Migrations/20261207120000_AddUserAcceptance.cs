using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Rail.Api.Models;

#nullable disable

namespace Rail.Api.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261207120000_AddUserAcceptance")]
public sealed class AddUserAcceptance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE [COLLABORATION].[__UserAcceptance__] (
                [Id] int IDENTITY(1,1) NOT NULL,
                [MainId] int NOT NULL,
                [UserId] uniqueidentifier NOT NULL,
                [Accept] bit NOT NULL,
                [IdentityUserId] AS (CONVERT(nvarchar(450), [UserId]) COLLATE SQL_Latin1_General_CP1_CI_AS) PERSISTED,
                CONSTRAINT [PK___UserAcceptance__] PRIMARY KEY ([Id]),
                CONSTRAINT [FK___UserAcceptance_____Main__] FOREIGN KEY ([MainId]) REFERENCES [COLLABORATION].[__Main__] ([Id]),
                CONSTRAINT [FK___UserAcceptance___AspNetUsers] FOREIGN KEY ([IdentityUserId]) REFERENCES [Identity].[AspNetUsers] ([Id])
            );
            CREATE INDEX [IX___UserAcceptance___MainId] ON [COLLABORATION].[__UserAcceptance__] ([MainId]);
            CREATE INDEX [IX___UserAcceptance___IdentityUserId] ON [COLLABORATION].[__UserAcceptance__] ([IdentityUserId]);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TABLE [COLLABORATION].[__UserAcceptance__];");
    }
}
