using System.ComponentModel.DataAnnotations;

namespace Identity.Application.DTOs;

public sealed class RefreshTokenRequest
{
    [Required]
    public string RefreshToken { get; set; } = string.Empty;
}
