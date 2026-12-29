using Alias.Core.Audit;
using Alias.Core.Domain;

namespace Alias.Core.Tests;

/// <summary>G2-04 and CRM shared rules §4: one declaration of the audited fields, and the changes built from it.</summary>
public sealed class AuditFieldsTests
{
    private static readonly AuditFields<Person> Fields = new(
        new AuditField<Person>("city", AuditFieldClassification.Plain, static p => p.City),
        new AuditField<Person>("nickname", AuditFieldClassification.Personal, static p => p.Nickname),
        new AuditField<Person>("score", AuditFieldClassification.Plain, static p => p.Score));

    [Fact(DisplayName = "AT-M2-007 unit a creation lists every field that has a value, in declaration order, with its classification")]
    public void CreationListsTheSetFields()
    {
        var changes = Fields.Created(new Person { City = "Rabat", Nickname = "Momo" });

        Assert.Equal(
            new[]
            {
                new AuditFieldChange("city", null, "Rabat", AuditFieldClassification.Plain),
                new AuditFieldChange("nickname", null, "Momo", AuditFieldClassification.Personal)
            },
            changes);
    }

    [Fact(DisplayName = "AT-M2-007 unit an update lists only the changed fields, before and after, including a cleared one")]
    public void UpdateListsTheChangedFields()
    {
        var person = new Person { City = "Rabat", Nickname = "Momo", Score = 3 };
        var before = Fields.Snapshot(person);

        person.City = null;
        person.Score = 4;

        Assert.Equal(
            new[]
            {
                new AuditFieldChange("city", "Rabat", null, AuditFieldClassification.Plain),
                new AuditFieldChange("score", 3, 4, AuditFieldClassification.Plain)
            },
            Fields.Changed(before, person));
    }

    [Fact(DisplayName = "AT-M2-007 unit an update that changes nothing gives no change")]
    public void UnchangedUpdateIsEmpty()
    {
        var person = new Person { City = "Rabat", Score = 3 };
        var before = Fields.Snapshot(person);

        person.City = string.Concat("Ra", "bat");
        person.Score = 3;

        Assert.Empty(Fields.Changed(before, person));
    }

    [Fact(DisplayName = "G2-04 unit an undeclared field has no classification, and a field cannot be declared twice")]
    public void UndeclaredAndDuplicateFieldsAreRefused()
    {
        Assert.Equal(AuditFieldClassification.Personal, Fields.ClassificationOf("nickname"));
        Assert.Throws<ArgumentException>(() => Fields.ClassificationOf("Nickname"));
        Assert.Throws<ArgumentException>(() => new AuditFields<Person>(
            new AuditField<Person>("city", AuditFieldClassification.Plain, static p => p.City),
            new AuditField<Person>("city", AuditFieldClassification.Personal, static p => p.City)));
    }

    [Fact(DisplayName = "G2-04 unit an audited change has no default classification")]
    public void ClassificationIsMandatory()
    {
        var parameters = typeof(AuditFieldChange).GetConstructors()
            .SelectMany(static constructor => constructor.GetParameters())
            .Where(static parameter => parameter.ParameterType == typeof(AuditFieldClassification))
            .ToList();

        Assert.NotEmpty(parameters);
        Assert.All(parameters, static parameter => Assert.False(parameter.HasDefaultValue));
    }

    private sealed class Person
    {
        public string? City { get; set; }

        public string? Nickname { get; set; }

        public int? Score { get; set; }
    }
}
