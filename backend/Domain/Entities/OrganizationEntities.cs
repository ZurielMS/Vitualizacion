using InfrastructureControlCenter.Domain.Common;

namespace InfrastructureControlCenter.Domain.Entities;

public class Organization : SoftDeletableEntity
{
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<Project> Projects { get; set; } = new List<Project>();
    public ICollection<User> Users { get; set; } = new List<User>();
    public ICollection<Role> Roles { get; set; } = new List<Role>();
}

public class Project : SoftDeletableEntity
{
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Department { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<EnvironmentEntity> Environments { get; set; } = new List<EnvironmentEntity>();
    public ICollection<Host> Hosts { get; set; } = new List<Host>();
}

public class EnvironmentEntity : SoftDeletableEntity
{
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public bool IsProduction { get; set; }

    public ICollection<Host> Hosts { get; set; } = new List<Host>();
}
