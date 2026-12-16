using BandFounder.Infrastructure;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BandFounder.Api.Migrations;

[DbContext(typeof(BandFounderDbContext))]
[Migration("20261216000100_SeparateSpotifyImports")]
public class SeparateSpotifyImports : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Manual artists received GUIDs. Imports could reuse a manual record by name
        // and enrich it, but the join table did not record who selected it manually.
        migrationBuilder.Sql("""
            -- Even an import with no genres or popularity could match a shared
            -- name. Keep the manually created name available for re-selection.
            DELETE FROM "AccountArtist" aa
            WHERE aa."ArtistsId" IN (
                SELECT "ArtistsId" FROM "AccountArtist" GROUP BY "ArtistsId" HAVING count(*) > 1
            ) OR EXISTS (
                SELECT 1 FROM "Artists" a WHERE a."Id" = aa."ArtistsId" AND a."Popularity" <> 0
            ) OR EXISTS (
                SELECT 1 FROM "ArtistGenre" g WHERE g."ArtistsId" = aa."ArtistsId"
            );
            -- Retain the application genre list and members' listing choices.
            DELETE FROM "Genres" g
            WHERE g."Name" NOT IN (
                'Pop', 'Hip-Hop', 'Rap', 'Rock', 'Indie', 'Electronic', 'Dance', 'R&B',
                'Soul', 'Jazz', 'Classical', 'Metal', 'Punk', 'Reggae', 'Funk', 'Blues',
                'Country', 'K-Pop', 'Folk', 'Edm', 'Trap', 'Ambient', 'House', 'Techno',
                'Dubstep', 'Grunge', 'Synthwave'
            ) AND NOT EXISTS (SELECT 1 FROM "Listings" l WHERE l."GenreName" = g."Name")
              AND EXISTS (SELECT 1 FROM "ArtistGenre" ag WHERE ag."GenresName" = g."Name");

            DELETE FROM "Artists"
            WHERE "Id" !~* '^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$';

            DELETE FROM "ArtistGenre";
            UPDATE "Artists" SET "Popularity" = 0 WHERE "Popularity" <> 0;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Personal data removed during the upgrade cannot be reconstructed.
    }
}
