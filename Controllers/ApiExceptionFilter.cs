using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Npgsql;
using StudioManagement.Services;

namespace StudioManagement.Controllers;

// Geçersiz giriş, bulunamayan kayıt ve veritabanı hatasını farklı HTTP durumlarıyla döndürür.
public class ApiExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        var status = context.Exception switch
        {
            ValidationException => StatusCodes.Status400BadRequest,
            KeyNotFoundException => StatusCodes.Status404NotFound,
            ConflictException => StatusCodes.Status409Conflict,   // [Armanio] ör. oturumu olan salonu silmek
            PostgresException { SqlState: "23503" } => StatusCodes.Status409Conflict, // ilişkili kayıt varken silme
            PostgresException { SqlState: "23505" } => StatusCodes.Status409Conflict, // aynı kayıt iki kez
            PostgresException { SqlState: "23P01" } => StatusCodes.Status409Conflict, // saati kesişen ders (07 SQL)
            PostgresException { SqlState: "23514" } => StatusCodes.Status400BadRequest, // veritabanı CHECK kuralı
            NpgsqlException => StatusCodes.Status503ServiceUnavailable,
            _ => 0
        };
        // Tanınmayan hataları burada değiştirmeyiz; ASP.NET Core kendi hata akışını işletir.
        if (status == 0) return;
        context.Result = new ObjectResult(new ProblemDetails
        {
            Status = status,
            Title = status switch { 400 => "Giriş geçersiz.", 404 => "Kayıt bulunamadı.", 409 => "İşlem mevcut kayıtlarla çakışıyor.", _ => "Veritabanı işlemi tamamlanamadı." },
            Detail = status switch
            {
                503 => "Backend veritabanı bağlantısını ve şemasını kontrol edin.",
                400 when context.Exception is PostgresException => "Gönderilen değer veritabanı kurallarına uymuyor.",
                409 when context.Exception is PostgresException { SqlState: "23P01" } => "Salon veya eğitmen bu saatte dolu.",
                409 when context.Exception is PostgresException => "Bu kayda bağlı başka kayıtlar var veya kayıt zaten mevcut.",
                _ => context.Exception.Message
            }
        }) { StatusCode = status };
        context.ExceptionHandled = true;
    }
}
