# Notification Microservice

## Overview

The Notification microservice provides real-time notification delivery to connected clients via SignalR WebSocket hubs. Other microservices send notifications through gRPC streaming calls, and this service routes them to the appropriate recipients: individual users, groups, or broadcast to all connected clients of a tenant. It maintains an audit log of all notifications sent, tracks delivery success/failure, and uses a Redis backplane for horizontal scaling across multiple instances.

## Business Context

A modern SaaS platform needs real-time communication to keep users informed of events as they happen: an invoice was issued, a booking was confirmed, a payment was received, a document is overdue. Without a centralized notification service, each microservice would need to manage its own WebSocket connections, leading to duplicated infrastructure, inconsistent delivery guarantees, and inability to scale the real-time layer independently.

The Notification microservice solves this by providing a single hub that all clients connect to and a single gRPC interface that all backend microservices call to push messages. The service handles connection management, group membership, message routing, delivery tracking, and horizontal scaling transparently.

For a new developer: this is the "loudspeaker" of the platform. Backend services whisper into it via gRPC, and it shouts to the right people via WebSocket.

## Ubiquitous Language

| Term             | Definition                                                                                                                        |
| ---------------- | --------------------------------------------------------------------------------------------------------------------------------- |
| Notification     | A message sent to one or more connected clients in real-time. Contains an event name and a JSON payload.                          |
| Audience         | Who the notice is for: a user, a role or a whole tenant.                                                                           |
| Kind             | The stable type of the notice (e.g., "invoice.issued").                                                                            |
| PayloadPreview   | The notice payload, as JSON, that the client uses to render it.                                                                    |
| SentAt           | The timestamp when the notification was dispatched to the hub.                                                                     |
| WasSuccess       | Whether the live push did not throw. It does not mean that anyone received it.                                                     |
| FailureReason    | The error description if the live push threw (e.g., hub error).                                                                    |
| SignalR Hub      | The WebSocket endpoint that clients connect to for receiving real-time notifications.                                              |
| Redis Backplane  | A Redis pub/sub channel that synchronizes notification delivery across multiple service instances for horizontal scaling.           |
| gRPC Streaming   | The interface through which backend microservices push notifications to this service.                                               |
| Event Name       | A dotted identifier for the notification type (e.g., "invoice.issued", "booking.confirmed", "payment.received").                   |
| Inbox            | The gRPC service for notices that are stored.                                                                                      |
| LiveChannel      | The gRPC service for messages that only matter to whoever is connected.                                                            |
| Connection       | A WebSocket session between a client and the SignalR hub, identified by a connection ID.                                           |

## Domain Model

The main aggregate is `NotificationsAggregate`, the durable notice of the inbox: who it is for, its kind, the resource it leads to and whether the task it asked for is already done. The actual real-time delivery is handled by the SignalR infrastructure rather than domain logic.

```mermaid
classDiagram
    class NotificationsAggregate {
        +Guid Id
        +Audience Audience
        +string Kind
        +string Title
        +string Body
        +ResourceRef Resource
        +string PayloadPreview
        +Instant SentAt
        +bool WasSuccess
        +string FailureReason
        +CreateNotice()
        +Resolve()
        +MarkAsSent()
        +MarkAsFailed()
    }
```

## Data Dictionary

### NotificationsAggregate

The durable notice shown in the inbox. Live messages are not stored.

| Field          | Type             | Description                                              |
| -------------- | ---------------- | -------------------------------------------------------- |
| Id             | Guid             | Unique identifier of the notification record             |
| Audience       | Audience         | A user, a role or a whole tenant                         |
| Kind           | string           | Stable type of the notice                                |
| Title / Body   | string           | Fallback text when the client does not know the kind     |
| Resource       | ResourceRef?     | Module and aggregate the notice leads to                 |
| PayloadPreview | string?          | The notice payload, as JSON                              |
| SentAt         | Instant          | Timestamp when the notification was dispatched           |
| WasSuccess     | bool             | Whether the live push did not throw                      |
| FailureReason  | string?          | Error description if delivery failed                     |
| Tenant         | Guid             | Tenant that owns this notification                       |
| CreatedBy      | Guid             | Service or user that initiated the notification          |
| CreatedAt      | Instant          | UTC timestamp of record creation                         |

### Enumerations Reference

**AudienceKind:** User, Role, Tenant

## Integration Architecture

Notification receives notices and live messages from all microservices via gRPC and delivers them to connected clients via SignalR. The Redis backplane ensures messages reach clients regardless of which service instance they are connected to.

```mermaid
sequenceDiagram
    participant Inv as Invoicing
    participant Park as Parking
    participant Notif as Notification
    participant Redis as Redis Backplane
    participant Client as Frontend (SignalR)

    Inv->>Notif: gRPC Inbox.Notify (invoice.issued)
    Park->>Notif: gRPC LiveChannel.PushToUser (live message)
    Notif->>Redis: Publish to backplane
    Redis->>Notif: Distribute to all instances
    Notif->>Client: SignalR push (WebSocket)
```

## API Reference

### SignalR Hub

| Endpoint     | Description                                    |
| ------------ | ---------------------------------------------- |
| `/hubs/notifications` | WebSocket connection endpoint for clients      |

### gRPC Services

| Service             | Method           | Description                                       |
| ------------------- | ---------------- | ------------------------------------------------- |
| Inbox               | Notify           | Durable notice for users, roles or a whole tenant |
| Inbox               | Resolve          | Close the notices of a task already done          |
| LiveChannel         | PushToUser       | Live message to a user, not stored                |
| LiveChannel         | PushToGroup      | Live message to a group, not stored               |

### REST

| Method | Path                    | Description                              | Auth    |
| ------ | ----------------------- | ---------------------------------------- | ------- |
| GET    | `/api/Notification`     | The reader's inbox, paginated            | Bearer  |
| GET    | `/api/Notification/kinds` | Kinds present in the inbox             | Bearer  |
| GET    | `/api/Notification/unread-count` | Unread notices of the reader    | Bearer  |
| POST   | `/api/Notification/{id}/read` | Mark a notice as read              | Bearer  |
| POST   | `/api/Notification/read-all` | Mark every notice as read           | Bearer  |
| PUT    | `/api/Notification/devices/{installationId}` | Register a phone for push | Bearer |
| DELETE | `/api/Notification/devices/{installationId}` | Remove a phone      | Bearer  |

## Key Design Decisions

- **gRPC for inter-service communication:** Backend microservices use gRPC to push notifications, providing type-safe contracts and efficient binary serialization for high-throughput scenarios.

- **Redis backplane for scaling:** SignalR's Redis backplane ensures that notifications reach all connected clients regardless of which service instance handled the gRPC call, enabling horizontal scaling.

- **Two paths:** `Inbox` stores the notice so it survives a closed browser; `LiveChannel` stores nothing and only reaches whoever is connected.

- **Event-name convention:** Notifications use dotted event names (e.g., "invoice.issued", "booking.confirmed") to allow clients to subscribe to specific categories.

- **No redelivery on connection:** a notice nobody was looking at stays in the inbox, and clients re-read it over REST. `WasSuccess` means the live push did not throw, not that it arrived.

- **Tenant-scoped delivery:** Broadcast notifications only reach clients connected under the same tenant, ensuring tenant isolation at the real-time layer.

## Related Microservices

| Microservice | Direction     | Integration Point                                                    |
| ------------ | ------------- | -------------------------------------------------------------------- |
| Invoicing    | Inbound (gRPC)| Sends invoice.issued, invoice.paid, invoice.overdue notifications    |
| Parking      | Inbound (gRPC)| Sends booking.confirmed, reservation notifications                   |
| All Services | Inbound (gRPC)| Any microservice can send notifications via the gRPC interface       |
