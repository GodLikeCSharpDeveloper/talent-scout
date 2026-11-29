namespace TalentScout.Data.Entities;

public interface IOwnedEntity
{
    Guid OwnerId { get; set; }
}