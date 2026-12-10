using System.Threading.Tasks;
using Content.Server.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace Content.Tests.Server.Database;

/// <summary>
/// Регрессионный тест: NULL в profile.voice не должен ломать загрузку пользовательских данных.
/// </summary>
[TestFixture]
public sealed class ProfileVoiceNullableTests
{
    private const string CreateProfileTableSql = """
        CREATE TABLE profile (
            profile_id INTEGER NOT NULL CONSTRAINT PK_profile PRIMARY KEY,
            slot INTEGER NOT NULL,
            char_name TEXT NOT NULL,
            flavor_text TEXT NOT NULL,
            age INTEGER NOT NULL,
            sex TEXT NOT NULL,
            gender TEXT NOT NULL,
            species TEXT NOT NULL,
            organ_markings jsonb NULL,
            markings jsonb NULL,
            hair_name TEXT NOT NULL,
            hair_color TEXT NOT NULL,
            facial_hair_name TEXT NOT NULL,
            facial_hair_color TEXT NOT NULL,
            eye_color TEXT NOT NULL,
            skin_color TEXT NOT NULL,
            spawn_priority INTEGER NOT NULL,
            pref_unavailable INTEGER NOT NULL,
            preference_id INTEGER NOT NULL,
            width REAL NOT NULL,
            height REAL NOT NULL,
            body_type TEXT NOT NULL,
            voice TEXT NULL,
            hair_color_type INTEGER NOT NULL,
            hair_extended_color TEXT NOT NULL,
            facial_hair_color_type INTEGER NOT NULL,
            facial_hair_extended_color TEXT NOT NULL
        );
        """;

    private const string InsertProfileSql = """
        INSERT INTO profile (
            profile_id, slot, char_name, flavor_text, age, sex, gender, species,
            hair_name, hair_color, facial_hair_name, facial_hair_color, eye_color, skin_color,
            spawn_priority, pref_unavailable, preference_id, width, height, body_type, voice,
            hair_color_type, hair_extended_color, facial_hair_color_type, facial_hair_extended_color)
        VALUES (
            1, 0, 'Test', '', 18, 'Male', 'Male', 'Human',
            '', '', '', '', '', '',
            0, 0, 1, 1.0, 1.0, 'HumanNormal', NULL,
            0, '', 0, '');
        """;

    [Test]
    public async Task ProfileVoiceNullDoesNotThrow()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<SqliteServerDbContext>()
            .UseSqlite(connection)
            .Options;

        await using var db = new SqliteServerDbContext(options);

        await db.Database.ExecuteSqlRawAsync(CreateProfileTableSql);
        await db.Database.ExecuteSqlRawAsync(InsertProfileSql);

        var profile = await db.Profile.SingleAsync(p => p.Id == 1);

        Assert.That(profile.Voice, Is.Null.Or.Empty);
    }
}
