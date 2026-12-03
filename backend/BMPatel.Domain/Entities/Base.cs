namespace BMPatel.Domain.Entities;

public abstract class Entity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
}

/// <summary>Created/updated stamps, soft delete and optimistic concurrency (PostgreSQL xmin).</summary>
public abstract class AuditableEntity : Entity
{
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public Guid? UpdatedBy { get; set; }
    public bool IsDeleted { get; set; }
    public uint RowVersion { get; set; }
}

/// <summary>Marks entities that are not written to audit_logs row by row (bulk rows or secrets).</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class NoAuditAttribute : Attribute;

public abstract class MasterEntity : AuditableEntity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}
