using Appointments.Bll.DTOs.Appointments;
using Appointments.Bll.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Platform.ServiceDefaults.Authorization;


namespace Appointments.Api.Controllers;

[ApiController]
[Route("api/appointments")]
public sealed class AppointmentsController(
    IAppointmentService appointmentService) : ControllerBase
{
    // GET /api/appointments
    [HttpGet]
    [RequirePermission(PermissionPolicies.AppointmentsRead)]
    [ProducesResponseType(
        typeof(IReadOnlyList<AppointmentDto>),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AppointmentDto>>> GetAll(
        CancellationToken ct)
    {
        var appointments = await appointmentService.GetAllAsync(ct);

        return Ok(appointments);
    }

    // GET /api/appointments/{id}
    [HttpGet("{id:long}")]
    [RequirePermission(PermissionPolicies.AppointmentsRead)]
    [ProducesResponseType(
        typeof(AppointmentDto),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AppointmentDto>> GetById(
        long id,
        CancellationToken ct)
    {
        var appointment = await appointmentService.GetByIdAsync(id, ct);

        return Ok(appointment);
    }

    // POST /api/appointments
    [HttpPost]
    [RequirePermission(PermissionPolicies.AppointmentsCreate)]
    [ProducesResponseType(
        typeof(AppointmentDto),
        StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AppointmentDto>> Create(
        [FromBody] CreateAppointmentDto input,
        CancellationToken ct)
    {
        var created = await appointmentService.CreateAsync(input, ct);

        return CreatedAtAction(
            nameof(GetById),
            new { id = created.AppointmentId },
            created);
    }

    // PUT /api/appointments/{id}
    [HttpPut("{id:long}")]
    [RequirePermission(PermissionPolicies.AppointmentsUpdate)]
    [ProducesResponseType(
        typeof(AppointmentDto),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AppointmentDto>> Update(
        long id,
        [FromBody] UpdateAppointmentDto input,
        CancellationToken ct)
    {
        var updated = await appointmentService.UpdateAsync(id, input, ct);

        return Ok(updated);
    }

    // DELETE /api/appointments/{id}
    [HttpDelete("{id:long}")]
    [RequirePermission(PermissionPolicies.AppointmentsDelete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        long id,
        CancellationToken ct)
    {
        await appointmentService.DeleteAsync(id, ct);

        return NoContent();
    }
}