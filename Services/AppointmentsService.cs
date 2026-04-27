using Microsoft.Data.SqlClient;
using Tutorial7.DTOs;

namespace Tutorial7.Services;

public class AppointmentsService : IAppointmentsService
{
    private readonly string _connectionString;

    public AppointmentsService(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection is not configured.");
    }
    
    public async Task<IEnumerable<AppointmentListDto>> GetAllAppointmentsAsync(string? status, string? patientLastName)
    {
        var query = @"
            SELECT
                a.IdAppointment,
                a.AppointmentDate,
                a.Status,
                a.Reason,
                p.FirstName + N' ' + p.LastName AS PatientFullName,
                p.Email AS PatientEmail
            FROM dbo.Appointments a
            JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
            WHERE (@Status IS NULL OR a.Status = @Status)
              AND (@PatientLastName IS NULL OR p.LastName = @PatientLastName)
            ORDER BY a.AppointmentDate";

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(query, connection);
        command.Parameters.Add(new SqlParameter("@Status", (object?)status ?? DBNull.Value));
        command.Parameters.Add(new SqlParameter("@PatientLastName", (object?)patientLastName ?? DBNull.Value));

        await using var reader = await command.ExecuteReaderAsync();

        var appointments = new List<AppointmentListDto>();
        while (await reader.ReadAsync())
        {
            var appointment = new AppointmentListDto
            {
                IdAppointment = reader.GetInt32(0),
                AppointmentDate = reader.GetDateTime(1),
                Status = reader.GetString(2),
                Reason = reader.GetString(3),
                PatientFullName = reader.GetString(4),
                PatientEmail = reader.GetString(5)
            };
            appointments.Add(appointment);
        }

        return appointments;
    }

    public async Task<AppointmentDetailsDto?> GetAppointmentByIdAsync(int id)
    {
        var query = @"
            SELECT
                a.IdAppointment,
                a.AppointmentDate,
                a.Status,
                a.Reason,
                a.InternalNotes,
                a.CreatedAt,
                p.FirstName + N' ' + p.LastName AS PatientFullName,
                p.Email AS PatientEmail,
                p.PhoneNumber AS PatientPhone,
                d.FirstName + N' ' + d.LastName AS DoctorFullName,
                d.LicenseNumber AS DoctorLicenseNumber,
                s.Name AS SpecializationName
            FROM dbo.Appointments a
            JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
            JOIN dbo.Doctors d ON d.IdDoctor = a.IdDoctor
            JOIN dbo.Specializations s ON s.IdSpecialization = d.IdSpecialization
            WHERE a.IdAppointment = @IdAppointment";

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(query, connection);
        command.Parameters.Add(new SqlParameter("@IdAppointment", id));

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
        {
            return null;
        }

        var appointment = new AppointmentDetailsDto
        {
            IdAppointment = reader.GetInt32(0),
            AppointmentDate = reader.GetDateTime(1),
            Status = reader.GetString(2),
            Reason = reader.GetString(3),
            InternalNotes = reader.IsDBNull(4) ? null : reader.GetString(4),
            CreatedAt = reader.GetDateTime(5),
            PatientFullName = reader.GetString(6),
            PatientEmail = reader.GetString(7),
            PatientPhone = reader.GetString(8),
            DoctorFullName = reader.GetString(9),
            DoctorLicenseNumber = reader.GetString(10),
            SpecializationName = reader.GetString(11)
        };

        return appointment;
    }

    public async Task<int> CreateAppointmentAsync(CreateAppointmentRequestDto dto)
    {
        // Validate Reason
        if (string.IsNullOrWhiteSpace(dto.Reason))
        {
            throw new ArgumentException("Reason cannot be empty.");
        }

        if (dto.Reason.Length > 250)
        {
            throw new ArgumentException("Reason cannot exceed 250 characters.");
        }

        // Validate AppointmentDate is not in the past
        if (dto.AppointmentDate < DateTime.UtcNow)
        {
            throw new ArgumentException("Appointment date cannot be in the past.");
        }

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        // Check if patient exists and is active
        var checkPatientQuery = "SELECT IsActive FROM dbo.Patients WHERE IdPatient = @IdPatient";
        await using var checkPatientCommand = new SqlCommand(checkPatientQuery, connection);
        checkPatientCommand.Parameters.Add(new SqlParameter("@IdPatient", dto.IdPatient));

        var patientActive = await checkPatientCommand.ExecuteScalarAsync();
        if (patientActive == null)
        {
            throw new ArgumentException("Patient does not exist.");
        }

        if (!(bool)patientActive)
        {
            throw new ArgumentException("Patient is not active.");
        }

        // Check if doctor exists and is active
        var checkDoctorQuery = "SELECT IsActive FROM dbo.Doctors WHERE IdDoctor = @IdDoctor";
        await using var checkDoctorCommand = new SqlCommand(checkDoctorQuery, connection);
        checkDoctorCommand.Parameters.Add(new SqlParameter("@IdDoctor", dto.IdDoctor));

        var doctorActive = await checkDoctorCommand.ExecuteScalarAsync();
        if (doctorActive == null)
        {
            throw new ArgumentException("Doctor does not exist.");
        }

        if (!(bool)doctorActive)
        {
            throw new ArgumentException("Doctor is not active.");
        }

        // Check for scheduling conflict
        var conflictQuery = @"
            SELECT COUNT(1)
            FROM dbo.Appointments
            WHERE IdDoctor = @IdDoctor
              AND AppointmentDate = @AppointmentDate
              AND Status = 'Scheduled'";

        await using var conflictCommand = new SqlCommand(conflictQuery, connection);
        conflictCommand.Parameters.Add(new SqlParameter("@IdDoctor", dto.IdDoctor));
        conflictCommand.Parameters.Add(new SqlParameter("@AppointmentDate", dto.AppointmentDate));

        var conflictCount = Convert.ToInt32(await conflictCommand.ExecuteScalarAsync());
        if (conflictCount > 0)
        {
            throw new InvalidOperationException("Doctor already has a scheduled appointment at this time.");
        }

        // Insert new appointment
        var insertQuery = @"
            INSERT INTO dbo.Appointments (IdPatient, IdDoctor, AppointmentDate, Status, Reason)
            OUTPUT INSERTED.IdAppointment
            VALUES (@IdPatient, @IdDoctor, @AppointmentDate, 'Scheduled', @Reason)";

        await using var insertCommand = new SqlCommand(insertQuery, connection);
        insertCommand.Parameters.Add(new SqlParameter("@IdPatient", dto.IdPatient));
        insertCommand.Parameters.Add(new SqlParameter("@IdDoctor", dto.IdDoctor));
        insertCommand.Parameters.Add(new SqlParameter("@AppointmentDate", dto.AppointmentDate));
        insertCommand.Parameters.Add(new SqlParameter("@Reason", dto.Reason));

        var newId = Convert.ToInt32(await insertCommand.ExecuteScalarAsync());
        return newId;
    }

    public async Task<bool> UpdateAppointmentAsync(int id, UpdateAppointmentRequestDto dto)
    {
        // Validate Status
        var validStatuses = new[] { "Scheduled", "Completed", "Cancelled" };
        if (!validStatuses.Contains(dto.Status))
        {
            throw new ArgumentException("Status must be one of: Scheduled, Completed, Cancelled.");
        }

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        // Fetch existing appointment
        var fetchQuery = "SELECT Status, AppointmentDate FROM dbo.Appointments WHERE IdAppointment = @IdAppointment";
        await using var fetchCommand = new SqlCommand(fetchQuery, connection);
        fetchCommand.Parameters.Add(new SqlParameter("@IdAppointment", id));

        await using var reader = await fetchCommand.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return false; // Not found
        }

        var currentStatus = reader.GetString(0);
        var currentAppointmentDate = reader.GetDateTime(1);
        await reader.CloseAsync();

        // Check if completed and date is being changed
        if (currentStatus == "Completed" && dto.AppointmentDate != currentAppointmentDate)
        {
            throw new InvalidOperationException("Cannot change appointment date for completed appointments.");
        }

        // Check if patient exists and is active
        var checkPatientQuery = "SELECT IsActive FROM dbo.Patients WHERE IdPatient = @IdPatient";
        await using var checkPatientCommand = new SqlCommand(checkPatientQuery, connection);
        checkPatientCommand.Parameters.Add(new SqlParameter("@IdPatient", dto.IdPatient));

        var patientActive = await checkPatientCommand.ExecuteScalarAsync();
        if (patientActive == null)
        {
            throw new ArgumentException("Patient does not exist.");
        }

        if (!(bool)patientActive)
        {
            throw new ArgumentException("Patient is not active.");
        }

        // Check if doctor exists and is active
        var checkDoctorQuery = "SELECT IsActive FROM dbo.Doctors WHERE IdDoctor = @IdDoctor";
        await using var checkDoctorCommand = new SqlCommand(checkDoctorQuery, connection);
        checkDoctorCommand.Parameters.Add(new SqlParameter("@IdDoctor", dto.IdDoctor));

        var doctorActive = await checkDoctorCommand.ExecuteScalarAsync();
        if (doctorActive == null)
        {
            throw new ArgumentException("Doctor does not exist.");
        }

        if (!(bool)doctorActive)
        {
            throw new ArgumentException("Doctor is not active.");
        }

        // Check for scheduling conflict if date is being changed
        if (dto.AppointmentDate != currentAppointmentDate)
        {
            var conflictQuery = @"
                SELECT COUNT(1)
                FROM dbo.Appointments
                WHERE IdDoctor = @IdDoctor
                  AND AppointmentDate = @AppointmentDate
                  AND Status = 'Scheduled'
                  AND IdAppointment != @IdAppointment";

            await using var conflictCommand = new SqlCommand(conflictQuery, connection);
            conflictCommand.Parameters.Add(new SqlParameter("@IdDoctor", dto.IdDoctor));
            conflictCommand.Parameters.Add(new SqlParameter("@AppointmentDate", dto.AppointmentDate));
            conflictCommand.Parameters.Add(new SqlParameter("@IdAppointment", id));

            var conflictCount = Convert.ToInt32(await conflictCommand.ExecuteScalarAsync());
            if (conflictCount > 0)
            {
                throw new InvalidOperationException("Doctor already has a scheduled appointment at this time.");
            }
        }

        // Update appointment
        var updateQuery = @"
            UPDATE dbo.Appointments
            SET IdPatient = @IdPatient,
                IdDoctor = @IdDoctor,
                AppointmentDate = @AppointmentDate,
                Status = @Status,
                Reason = @Reason,
                InternalNotes = @InternalNotes
            WHERE IdAppointment = @IdAppointment";

        await using var updateCommand = new SqlCommand(updateQuery, connection);
        updateCommand.Parameters.Add(new SqlParameter("@IdAppointment", id));
        updateCommand.Parameters.Add(new SqlParameter("@IdPatient", dto.IdPatient));
        updateCommand.Parameters.Add(new SqlParameter("@IdDoctor", dto.IdDoctor));
        updateCommand.Parameters.Add(new SqlParameter("@AppointmentDate", dto.AppointmentDate));
        updateCommand.Parameters.Add(new SqlParameter("@Status", dto.Status));
        updateCommand.Parameters.Add(new SqlParameter("@Reason", dto.Reason));
        updateCommand.Parameters.Add(new SqlParameter("@InternalNotes", (object?)dto.InternalNotes ?? DBNull.Value));

        await updateCommand.ExecuteNonQueryAsync();
        return true;
    }

    public async Task<bool> DeleteAppointmentAsync(int id)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        // Fetch appointment status
        var fetchQuery = "SELECT Status FROM dbo.Appointments WHERE IdAppointment = @IdAppointment";
        await using var fetchCommand = new SqlCommand(fetchQuery, connection);
        fetchCommand.Parameters.Add(new SqlParameter("@IdAppointment", id));

        var status = await fetchCommand.ExecuteScalarAsync();
        if (status == null)
        {
            return false; // Not found
        }

        if ((string)status == "Completed")
        {
            throw new InvalidOperationException("Cannot delete completed appointments.");
        }

        // Delete appointment
        var deleteQuery = "DELETE FROM dbo.Appointments WHERE IdAppointment = @IdAppointment";
        await using var deleteCommand = new SqlCommand(deleteQuery, connection);
        deleteCommand.Parameters.Add(new SqlParameter("@IdAppointment", id));

        await deleteCommand.ExecuteNonQueryAsync();
        return true;
    }
}