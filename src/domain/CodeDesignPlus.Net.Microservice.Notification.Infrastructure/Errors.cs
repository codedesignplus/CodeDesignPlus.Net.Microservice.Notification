using CodeDesignPlus.Net.Exceptions;

namespace CodeDesignPlus.Net.Microservice.Notification.Infrastructure;

public class Errors: IErrorCodes
{    
    public static readonly Error UnknownError = new("300");

    /// <summary>El teléfono pidió una plataforma de push para la que no hay plantilla.</summary>
    public static readonly Error PushPlatformIsNotSupported = new("301");
}
