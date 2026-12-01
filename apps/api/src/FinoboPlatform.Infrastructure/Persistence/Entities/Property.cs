using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

public partial class Property
{
    public Guid Id { get; set; }

    public string? PropertyType { get; set; }

    public int? SquareMeters { get; set; }

    public string? Address { get; set; }

    public int? ZipCode { get; set; }

    public string? City { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public string? DeletedReason { get; set; }

    public DateTime? DeletedAt { get; set; }

    public virtual ICollection<Loan> Loans { get; set; } = new List<Loan>();

    public virtual ICollection<PropertyValue> PropertyValues { get; set; } = new List<PropertyValue>();

    public virtual ICollection<Person> People { get; set; } = new List<Person>();
}
