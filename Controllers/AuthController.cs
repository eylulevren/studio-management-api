using Microsoft.AspNetCore.Mvc;
using StudioManagement.DTOs;
using StudioManagement.Services;

namespace StudioManagement.Controllers;

// [Armanio] Giriş isteğini AuthService'e iletir.
[ApiController]
[Route("api/auth")]
public class AuthController(AuthService service) : ControllerBase
{
    [HttpPost("login")]
    [EndpointSummary("Yönetici şifresiyle giriş yapar")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public ActionResult<LoginDto> Login(LoginRequest request)
    {
        if (!service.Enabled) return Ok(new LoginDto(""));
        var token = service.Login(request.Password ?? "", out var locked);
        if (locked) return Problem("Çok fazla yanlış deneme. 1 dakika sonra tekrar deneyin.", statusCode: StatusCodes.Status429TooManyRequests);
        if (token is null) return Problem("Şifre yanlış.", statusCode: StatusCodes.Status401Unauthorized);
        return Ok(new LoginDto(token));
    }
}
