namespace CodeDesignPlus.Net.Microservice.Notification.Domain.Services;

/// <summary>
/// Lo que viaja en una push: el mismo título y cuerpo que el aviso de la bandeja y lo necesario para abrirlo.
/// </summary>
/// <param name="NotificationId">El aviso de la bandeja.</param>
/// <param name="Tenant">El tenant del aviso.</param>
/// <param name="Kind">Clave estable del tipo de aviso.</param>
/// <param name="Title">Título del aviso.</param>
/// <param name="Body">Cuerpo del aviso.</param>
/// <param name="Module">Módulo del recurso al que lleva el aviso, si lleva a alguno.</param>
/// <param name="AggregateId">Agregado al que lleva el aviso, si lleva a alguno.</param>
/// <param name="Silent">Si el teléfono lo muestra sin sonar.</param>
public sealed record PushMessage(Guid NotificationId, Guid Tenant, string Kind, string Title, string Body, string? Module, string? AggregateId, bool Silent = false);
