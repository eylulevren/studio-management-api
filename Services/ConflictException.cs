namespace StudioManagement.Services;

// [Armanio] İstek geçerli ama mevcut kayıtlarla çakışıyorsa (ör. oturumu olan salonu silmek) fırlatılır.
// ApiExceptionFilter bunu 409 Conflict yanıtına çevirir.
public class ConflictException(string message) : Exception(message);
