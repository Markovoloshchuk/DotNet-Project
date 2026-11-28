
using System.Net;
using Grpc.Core;
using GrpcStatusCode = Grpc.Core.StatusCode;
using Microsoft.AspNetCore.Mvc;
using Platform.Aggregator.Exceptions;
using Platform.Aggregator.Models;
using Platform.Aggregator.Services;

namespace Platform.Aggregator.Controllers;

[ApiController]
[Route("api/aggregator")]
public sealed class AggregatorController : ControllerBase
{
    private readonly AppointmentAggregationService _aggregationService;

    public AggregatorController(
        AppointmentAggregationService aggregationService)
    {
        _aggregationService = aggregationService;
    }

    [HttpGet("appointments/{id:int}/full")]
    [ProducesResponseType(typeof(AppointmentFullResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    public async Task<ActionResult<AppointmentFullResponse>> GetFullAppointment(
        int id,
        CancellationToken cancellationToken)
    {
        if (id <= 0)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid appointment ID",
                Detail = "Appointment ID must be greater than zero.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        try
        {
            var result = await _aggregationService.GetFullAsync(
                id,
                cancellationToken);

            return Ok(result);
        }
        catch (CatalogDependencyException exception)
        {
            var isTimeout = exception.InnerException switch
            {
                RpcException
                {
                    StatusCode: GrpcStatusCode.DeadlineExceeded
                } => true,

                OperationCanceledException => true,

                TimeoutException => true,

                _ => false
            };

            var statusCode = isTimeout
                ? StatusCodes.Status504GatewayTimeout
                : StatusCodes.Status502BadGateway;

            return StatusCode(
                statusCode,
                new ProblemDetails
                {
                    Title = isTimeout
                        ? "Catalog service timeout"
                        : "Catalog service unavailable",

                    Detail = isTimeout
                        ? "The required Catalog service did not respond in time."
                        : "The required Catalog service could not provide medical service data.",

                    Status = statusCode
                });
        }
        catch (RpcException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (RpcException exception)
            when (exception.StatusCode == GrpcStatusCode.NotFound)
        {
            return NotFound(new ProblemDetails
            {
                Title = "Appointment not found",
                Detail = $"Appointment with ID {id} was not found.",
                Status = StatusCodes.Status404NotFound
            });
        }
        catch (RpcException exception)
            when (exception.StatusCode == GrpcStatusCode.InvalidArgument)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid appointment request",
                Detail = "The Appointments service rejected the request.",
                Status = StatusCodes.Status400BadRequest
            });
        }
        catch (RpcException exception)
            when (exception.StatusCode == GrpcStatusCode.Unavailable)
        {
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new ProblemDetails
                {
                    Title = "Appointments service unavailable",
                    Detail = "Could not retrieve the requested appointment.",
                    Status = StatusCodes.Status502BadGateway
                });
        }
        catch (RpcException exception)
            when (exception.StatusCode == GrpcStatusCode.DeadlineExceeded)
        {
            return StatusCode(
                StatusCodes.Status504GatewayTimeout,
                new ProblemDetails
                {
                    Title = "Appointments service timeout",
                    Detail = "The primary service did not respond in time.",
                    Status = StatusCodes.Status504GatewayTimeout
                });
        }
        catch (RpcException)
        {
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new ProblemDetails
                {
                    Title = "Appointments service error",
                    Detail = "The primary service returned a gRPC error.",
                    Status = StatusCodes.Status502BadGateway
                });
        }
        catch (HttpRequestException exception)
            when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return NotFound(new ProblemDetails
            {
                Title = "Appointment not found",
                Detail = $"Appointment with ID {id} was not found.",
                Status = StatusCodes.Status404NotFound
            });
        }
        catch (HttpRequestException)
        {
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new ProblemDetails
                {
                    Title = "Appointments service unavailable",
                    Detail = "Could not retrieve the requested appointment.",
                    Status = StatusCodes.Status502BadGateway
                });
        }
        catch (OperationCanceledException)
            when (!cancellationToken.IsCancellationRequested)
        {
            return StatusCode(
                StatusCodes.Status504GatewayTimeout,
                new ProblemDetails
                {
                    Title = "Appointments service timeout",
                    Detail = "The primary service did not respond in time.",
                    Status = StatusCodes.Status504GatewayTimeout
                });
        }
    }
}
