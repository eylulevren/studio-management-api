namespace StudioManagement.DTOs;

// [Armanio] Giriş isteği ve yanıtı.
public record LoginRequest(string? Password);
public record LoginDto(string Token);
