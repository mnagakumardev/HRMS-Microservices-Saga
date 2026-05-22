namespace HRMS.Services.TrainingService.Models;

public class TrainingProfile
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public string Department { get; set; } = string.Empty;
    public int YearsOfExperience { get; set; }
    public List<string> Skills { get; set; } = new();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

public class TrainingEnrollment
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public Guid TrainingProfileId { get; set; }
    public string TrainingName { get; set; } = string.Empty;
    public string TrainingCategory { get; set; } = string.Empty; // Technical, Soft Skills, Leadership
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string Status { get; set; } = "Enrolled"; // Enrolled, InProgress, Completed, Cancelled
    public int ProgressPercentage { get; set; } = 0;
    public string? CertificationId { get; set; }
    public DateTime? CertificationDate { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

public class Certification
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public string CertificationName { get; set; } = string.Empty;
    public string IssuingBody { get; set; } = string.Empty;
    public DateTime IssuedDate { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public string CertificateUrl { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
