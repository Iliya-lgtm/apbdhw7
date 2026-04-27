using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Tutorial7.DTOs;
using Tutorial7.Services;

namespace Tutorial7.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AppointmentsController : ControllerBase
    {
        private readonly IAppointmentsService _appointmentsService;

        public AppointmentsController(IAppointmentsService appointmentsService)
        {
            _appointmentsService = appointmentsService;
        }
        
        [HttpGet]
        public async Task<IActionResult> Get([FromQuery] string? status, [FromQuery] string? patientLastName)
        {
            var appointments = await _appointmentsService.GetAllAppointmentsAsync(status, patientLastName);
            return Ok(appointments);
        }

        [HttpGet("{idAppointment}")]
        public async Task<IActionResult> GetById(int idAppointment)
        {
            var appointment = await _appointmentsService.GetAppointmentByIdAsync(idAppointment);

            if (appointment == null)
            {
                return NotFound(new ErrorResponseDto { Message = "Appointment not found." });
            }

            return Ok(appointment);
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateAppointmentRequestDto dto)
        {
            try
            {
                var newId = await _appointmentsService.CreateAppointmentAsync(dto);
                return CreatedAtAction(nameof(GetById), new { idAppointment = newId }, null);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new ErrorResponseDto { Message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new ErrorResponseDto { Message = ex.Message });
            }
        }

        [HttpPut("{idAppointment}")]
        public async Task<IActionResult> Update(int idAppointment, [FromBody] UpdateAppointmentRequestDto dto)
        {
            try
            {
                var success = await _appointmentsService.UpdateAppointmentAsync(idAppointment, dto);
                if (!success)
                {
                    return NotFound(new ErrorResponseDto { Message = "Appointment not found." });
                }

                return Ok();
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new ErrorResponseDto { Message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new ErrorResponseDto { Message = ex.Message });
            }
        }

        [HttpDelete("{idAppointment}")]
        public async Task<IActionResult> Delete(int idAppointment)
        {
            try
            {
                var success = await _appointmentsService.DeleteAppointmentAsync(idAppointment);
                if (!success)
                {
                    return NotFound(new ErrorResponseDto { Message = "Appointment not found." });
                }

                return NoContent();
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new ErrorResponseDto { Message = ex.Message });
            }
        }
    }
}
