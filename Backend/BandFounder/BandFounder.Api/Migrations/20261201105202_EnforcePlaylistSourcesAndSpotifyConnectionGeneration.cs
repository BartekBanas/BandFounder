using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BandFounder.Api.Migrations
{
    /// <inheritdoc />
    public partial class EnforcePlaylistSourcesAndSpotifyConnectionGeneration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ConnectionGeneration",
                table: "SpotifyTokens",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.Sql("""
                UPDATE "SpotifyTokens" SET "ConnectionGeneration" = gen_random_uuid();
                ALTER TABLE "SpotifyTokens" ALTER COLUMN "ConnectionGeneration" DROP DEFAULT;

                DELETE FROM "AccountArtistSource" AS source
                WHERE source."LinkedPlaylistId" IS NOT NULL
                  AND NOT EXISTS (
                    SELECT 1 FROM "LinkedPlaylist" AS playlist
                    WHERE playlist."AccountId" = source."AccountsId"
                      AND playlist."SpotifyId" = source."LinkedPlaylistId"
                  );

                DELETE FROM "AccountArtist" AS link
                WHERE NOT EXISTS (
                    SELECT 1 FROM "AccountArtistSource" AS source
                    WHERE source."AccountsId" = link."AccountsId"
                      AND source."ArtistsId" = link."ArtistsId"
                );
                """);

            migrationBuilder.CreateIndex(
                name: "IX_AccountArtistSource_AccountsId_LinkedPlaylistId",
                table: "AccountArtistSource",
                columns: new[] { "AccountsId", "LinkedPlaylistId" });

            migrationBuilder.AddForeignKey(
                name: "FK_AccountArtistSource_LinkedPlaylist_AccountsId_LinkedPlaylis~",
                table: "AccountArtistSource",
                columns: new[] { "AccountsId", "LinkedPlaylistId" },
                principalTable: "LinkedPlaylist",
                principalColumns: new[] { "AccountId", "SpotifyId" },
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AccountArtistSource_LinkedPlaylist_AccountsId_LinkedPlaylis~",
                table: "AccountArtistSource");

            migrationBuilder.DropIndex(
                name: "IX_AccountArtistSource_AccountsId_LinkedPlaylistId",
                table: "AccountArtistSource");

            migrationBuilder.DropColumn(
                name: "ConnectionGeneration",
                table: "SpotifyTokens");
        }
    }
}
