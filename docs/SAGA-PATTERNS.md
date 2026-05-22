# Saga Pattern Implementation Guide

## Overview

The Saga pattern is a way to manage data consistency across microservices in distributed transaction scenarios. There are two main implementations: **Orchestration** and **Choreography**.

## 1. Orchestration Pattern

### Definition
A central orchestrator service manages the workflow and tells participants what to do.

### Architecture

```
Client Request
    │
    ├─→ Saga Orchestrator
         │
         ├─→ Step 1: Employee Service
         ├─→ Step 2: Payroll Service
         ├─→ Step 3: Leave Service
         ├─→ Step 4: Training Service
         └─→ Step 5: Notification Service
```

### Employee Onboarding Saga Example

```csharp
// src/Services/SagaOrchestrator/Sagas/EmployeeOnboardingSaga.cs

public class EmployeeOnboardingSagaState : SagaStateMachineInstance
{
    public Guid CorrelationId { get; set; }
    public string CurrentState { get; set; }
    public Guid EmployeeId { get; set; }
    public string EmployeeName { get; set; }
    public decimal BaseSalary { get; set; }
    
    // Tracking which steps are completed
    public bool PayrollCreated { get; set; }
    public bool LeaveInitialized { get; set; }
    public bool TrainingProfileCreated { get; set; }
    public bool NotificationSent { get; set; }
}

public class EmployeeOnboardingStateMachine : MassTransitStateMachine<EmployeeOnboardingSagaState>
{
    public State Pending { get; private set; }
    public State PayrollPending { get; private set; }
    public State LeavePending { get; private set; }
    public State TrainingPending { get; private set; }
    public State NotificationPending { get; private set; }
    public State Completed { get; private set; }
    public State Failed { get; private set; }

    // Events
    public Event<EmployeeCreatedEvent> EmployeeCreated { get; private set; }
    public Event<PayrollAccountCreatedEvent> PayrollCreated { get; private set; }
    public Event<LeaveAccountInitializedEvent> LeaveInitialized { get; private set; }
    public Event<TrainingProfileCreatedEvent> TrainingCreated { get; private set; }
    public Event<NotificationSentEvent> NotificationSent { get; private set; }

    public EmployeeOnboardingStateMachine()
    {
        InstanceState(x => x.CurrentState);

        // Initial state
        Initially(
            When(EmployeeCreated)
                .Then(context =>
                {
                    context.Instance.EmployeeId = context.Data.EmployeeId;
                    context.Instance.EmployeeName = $"{context.Data.FirstName} {context.Data.LastName}";
                    context.Instance.BaseSalary = context.Data.BaseSalary;
                })
                .Publish(context => new CreatePayrollAccountCommand 
                { 
                    EmployeeId = context.Instance.EmployeeId,
                    BaseSalary = context.Instance.BaseSalary
                })
                .TransitionTo(PayrollPending)
        );

        // Payroll step
        During(PayrollPending,
            When(PayrollCreated)
                .Then(context => context.Instance.PayrollCreated = true)
                .Publish(context => new InitializeLeaveAccountCommand 
                { 
                    EmployeeId = context.Instance.EmployeeId 
                })
                .TransitionTo(LeavePending)
        );

        // Leave step
        During(LeavePending,
            When(LeaveInitialized)
                .Then(context => context.Instance.LeaveInitialized = true)
                .Publish(context => new CreateTrainingProfileCommand 
                { 
                    EmployeeId = context.Instance.EmployeeId 
                })
                .TransitionTo(TrainingPending)
        );

        // Training step
        During(TrainingPending,
            When(TrainingCreated)
                .Then(context => context.Instance.TrainingProfileCreated = true)
                .Publish(context => new SendWelcomeNotificationCommand 
                { 
                    EmployeeId = context.Instance.EmployeeId,
                    EmployeeName = context.Instance.EmployeeName
                })
                .TransitionTo(NotificationPending)
        );

        // Notification step
        During(NotificationPending,
            When(NotificationSent)
                .Then(context => context.Instance.NotificationSent = true)
                .TransitionTo(Completed)
        );

        // Error handling - compensation
        DuringAny(
            When(EmployeeCreated.Faulted)
                .Then(context => LogError(context, "Failed to create employee"))
                .TransitionTo(Failed),
            
            When(PayrollCreated.Faulted)
                .Then(context => CompensatePayroll(context))
                .TransitionTo(Failed),
            
            When(LeaveInitialized.Faulted)
                .Then(context => CompensateLeave(context))
                .Then(context => CompensatePayroll(context))
                .TransitionTo(Failed)
        );
    }

    private void CompensatePayroll(BehaviorContext<EmployeeOnboardingSagaState> context)
    {
        // Send command to rollback payroll account creation
    }

    private void CompensateLeave(BehaviorContext<EmployeeOnboardingSagaState> context)
    {
        // Send command to rollback leave account initialization
    }

    private void LogError(BehaviorContext<EmployeeOnboardingSagaState> context, string message)
    {
        // Log error for monitoring
    }
}
```

### Orchestration Advantages
✅ Clear workflow visibility
✅ Easy to understand and maintain
✅ Centralized error handling
✅ Easier to implement complex logic
✅ Better for large number of steps

### Orchestration Disadvantages
❌ Single point of failure (orchestrator)
❌ Potential bottleneck
❌ Requires careful implementation of state machine
❌ Increased complexity in orchestrator

---

## 2. Choreography Pattern

### Definition
Each service listens to events and responds by publishing new events. No central orchestrator.

### Architecture

```
Client Request
    │
    ├─→ Employee Service
         │
         └─→ Publishes: EmployeeCreatedEvent
              │
              ├─→ Payroll Service Listens
              │    └─→ Creates payroll account
              │         └─→ Publishes: PayrollAccountCreatedEvent
              │              │
              │              ├─→ Leave Service Listens
              │              │    └─→ Initializes leave account
              │              │         └─→ Publishes: LeaveAccountInitializedEvent
              │              │
              │              └─→ Training Service Listens
              │                   └─→ Creates training profile
              │
              ├─→ Leave Service Listens
              ├─→ Training Service Listens
              └─→ Notification Service Listens
```

### Implementation Example

```csharp
// Payroll Service - Event Handler
public class EmployeeCreatedEventHandler : IConsumer<EmployeeCreatedEvent>
{
    private readonly PayrollService _payrollService;
    private readonly IPublishEndpoint _publishEndpoint;
    private readonly ILogger<EmployeeCreatedEventHandler> _logger;

    public async Task Consume(ConsumeContext<EmployeeCreatedEvent> context)
    {
        var @event = context.Message;
        
        try
        {
            // Create payroll account
            var payrollAccountId = await _payrollService.CreatePayrollAccountAsync(
                @event.EmployeeId,
                @event.BaseSalary);

            // Publish success event
            var payrollEvent = new PayrollAccountCreatedEvent
            {
                PayrollAccountId = payrollAccountId,
                EmployeeId = @event.EmployeeId,
                BaseSalary = @event.BaseSalary,
                CorrelationId = @event.CorrelationId
            };

            await _publishEndpoint.Publish(payrollEvent);
            
            _logger.LogInformation($"Payroll account created for employee {payrollEvent.EmployeeId}");
        }
        catch (Exception ex)
        {
            _logger.LogError($"Failed to create payroll account: {ex.Message}");
            
            // Publish failure event for compensation
            var failureEvent = new EmployeeOnboardingFailedEvent
            {
                EmployeeId = @event.EmployeeId,
                Reason = $"Payroll account creation failed: {ex.Message}",
                CorrelationId = @event.CorrelationId
            };

            await _publishEndpoint.Publish(failureEvent);
        }
    }
}

// Leave Service - Event Handler
public class EmployeeCreatedEventHandler : IConsumer<EmployeeCreatedEvent>
{
    private readonly LeaveService _leaveService;
    private readonly IPublishEndpoint _publishEndpoint;

    public async Task Consume(ConsumeContext<EmployeeCreatedEvent> context)
    {
        var @event = context.Message;
        
        try
        {
            var leaveAccountId = await _leaveService.InitializeLeaveAccountAsync(
                @event.EmployeeId);

            var leaveEvent = new LeaveAccountInitializedEvent
            {
                LeaveAccountId = leaveAccountId,
                EmployeeId = @event.EmployeeId,
                AnnualLeaveBalance = 20,
                SickLeaveBalance = 10,
                CorrelationId = @event.CorrelationId
            };

            await _publishEndpoint.Publish(leaveEvent);
        }
        catch (Exception ex)
        {
            var failureEvent = new EmployeeOnboardingFailedEvent
            {
                EmployeeId = @event.EmployeeId,
                Reason = $"Leave account initialization failed: {ex.Message}",
                CorrelationId = @event.CorrelationId
            };

            await _publishEndpoint.Publish(failureEvent);
        }
    }
}

// Notification Service - Listens to multiple events
public class PayrollAccountCreatedEventHandler : IConsumer<PayrollAccountCreatedEvent>
{
    public async Task Consume(ConsumeContext<PayrollAccountCreatedEvent> context)
    {
        var @event = context.Message;
        await SendNotificationAsync(@event.EmployeeId, "Payroll account created");
    }
}

public class LeaveAccountInitializedEventHandler : IConsumer<LeaveAccountInitializedEvent>
{
    public async Task Consume(ConsumeContext<LeaveAccountInitializedEvent> context)
    {
        var @event = context.Message;
        await SendNotificationAsync(@event.EmployeeId, "Leave account initialized");
    }
}
```

### Choreography Advantages
✅ No single point of failure
✅ Easier to scale
✅ Services are loosely coupled
✅ Better resilience
✅ No central orchestrator needed

### Choreography Disadvantages
❌ Difficult to track overall workflow
❌ Hard to understand business logic
❌ Harder to implement compensation/rollback
❌ Event ordering issues
❌ Difficult debugging
❌ Risk of infinite loops

---

## 3. Hybrid Approach (Recommended)

Combine both patterns for optimal results:

```
Simple, Independent Operations: Use Choreography
  Example: Multiple services notifying about an event
  
Complex, Coordinated Workflows: Use Orchestration
  Example: Employee onboarding with strict sequence
```

### Example Architecture

```
EmployeeCreatedEvent
    │
    ├─→ [CHOREOGRAPHY] Notification Service
    │    (Independent - no sequence needed)
    │
    └─→ [ORCHESTRATION] Saga Orchestrator
         (Coordinates Payroll → Leave → Training sequence)
```

---

## 4. Best Practices

### Event Naming
```csharp
// ✅ Good - Clear intent
EmployeeCreatedEvent
PayrollAccountCreatedEvent
LeaveRequestApprovedEvent

// ❌ Bad - Unclear
EmployeeEvent
AccountEvent
RequestEvent
```

### Event Content
```csharp
// ✅ Good - Contains all necessary info
public record EmployeeCreatedEvent
{
    public Guid EmployeeId { get; set; }           // Unique identifier
    public string FirstName { get; set; }          // Business data
    public string Email { get; set; }              // Business data
    public decimal BaseSalary { get; set; }        // For downstream processing
    public Guid CorrelationId { get; set; }        // Tracking
    public Guid SagaId { get; set; }               // Saga tracking
    public DateTime Timestamp { get; set; }        // When it happened
}

// ❌ Bad - Missing required information
public record EmployeeCreatedEvent
{
    public Guid EmployeeId { get; set; }
    // Missing name, salary, etc.
}
```

### Error Handling
```csharp
// ✅ Good - Try-catch with proper error event
try
{
    await _service.ProcessAsync(data);
    await _publishEndpoint.Publish(successEvent);
}
catch (Exception ex)
{
    // Publish failure event for compensation
    await _publishEndpoint.Publish(failureEvent);
    _logger.LogError(ex.Message);
}

// ❌ Bad - Silently failing
try
{
    await _service.ProcessAsync(data);
}
catch { }
```

### Idempotency
```csharp
// ✅ Good - Idempotent operations
public async Task HandleEmployeeCreatedAsync(EmployeeCreatedEvent @event)
{
    // Check if already processed
    if (await _context.Employees.AnyAsync(e => e.Id == @event.EmployeeId))
        return; // Already processed, skip

    // Create employee
    var employee = new Employee { /* ... */ };
    await _context.SaveChangesAsync();
}
```

### Compensation Logic
```csharp
// ✅ Good - Clear compensation strategy
public async Task CompensatePayrollAsync(Guid payrollAccountId)
{
    var account = await _context.PayrollAccounts.FindAsync(payrollAccountId);
    if (account != null)
    {
        _context.PayrollAccounts.Remove(account);
        await _context.SaveChangesAsync();
        
        _logger.LogInformation($"Payroll account {payrollAccountId} compensated");
    }
}
```

---

## 5. Comparison Matrix

| Aspect | Orchestration | Choreography |
|--------|---------------|--------------|
| **Complexity** | High | Low-Medium |
| **Visibility** | Excellent | Difficult |
| **Scalability** | Limited | Excellent |
| **Failures** | Centralized handling | Distributed handling |
| **Testing** | Easier | Harder |
| **Performance** | Slower (extra hop) | Faster |
| **Learning Curve** | Steep | Gentle |
| **Best For** | Complex workflows | Simple events |

---

## 6. Implementation Checklist

- [ ] Define all events needed for workflow
- [ ] Choose pattern (Orchestration/Choreography/Hybrid)
- [ ] Design state machine (if using Orchestration)
- [ ] Implement event handlers
- [ ] Add error handling and compensation
- [ ] Implement idempotency checks
- [ ] Add correlation ID tracking
- [ ] Test failure scenarios
- [ ] Document workflow
- [ ] Setup monitoring and alerting

---

**Document Version**: 1.0
**Last Updated**: 2024
