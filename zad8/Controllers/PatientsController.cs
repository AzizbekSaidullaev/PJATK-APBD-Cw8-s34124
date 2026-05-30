using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using zad8.Models;

namespace zad8.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class PatientsController : ControllerBase
    {
        private readonly HospitalDbContext _context;

        public PatientsController(HospitalDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> GetPatients([FromQuery] string? search)
        {
            var query = _context.Patients
                .Include(p => p.Admissions)
                    .ThenInclude(a => a.Ward)
                .Include(p => p.BedAssignments)
                    .ThenInclude(ba => ba.Bed)
                        .ThenInclude(b => b.BedType)
                .Include(p => p.BedAssignments)
                    .ThenInclude(ba => ba.Bed)
                        .ThenInclude(b => b.Room)
                            .ThenInclude(r => r.Ward)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var searchPattern = $"%{search}%";
                query = query.Where(p => 
                    EF.Functions.Like(p.FirstName, searchPattern) || 
                    EF.Functions.Like(p.LastName, searchPattern));
            }

            var patients = await query.Select(p => new
            {
                pesel = p.Pesel,
                firstName = p.FirstName,
                lastName = p.LastName,
                age = p.Age,
                sex = p.Sex ? "Male" : "Female",
                admissions = p.Admissions.Select(a => new
                {
                    id = a.Id,
                    admissionDate = a.AdmissionDate,
                    dischargeDate = a.DischargeDate,
                    ward = new
                    {
                        id = a.Ward.Id,
                        name = a.Ward.Name,
                        description = a.Ward.Description
                    }
                }),
                bedAssignments = p.BedAssignments.Select(ba => new
                {
                    id = ba.Id,
                    from = ba.From,
                    to = ba.To,
                    bed = new
                    {
                        id = ba.Bed.Id,
                        bedType = new
                        {
                            id = ba.Bed.BedType.Id,
                            name = ba.Bed.BedType.Name,
                            description = ba.Bed.BedType.Description
                        },
                        room = new
                        {
                            id = ba.Bed.Room.Id,
                            hasTv = ba.Bed.Room.HasTv,
                            ward = new
                            {
                                id = ba.Bed.Room.Ward.Id,
                                name = ba.Bed.Room.Ward.Name,
                                description = ba.Bed.Room.Ward.Description
                            }
                        }
                    }
                })
            }).ToListAsync();

            return Ok(patients);
        }

        [HttpPost("{pesel}/bedassignments")]
        public async Task<IActionResult> AssignBed(string pesel, [FromBody] BedAssignmentRequestDto request)
        {
            var patientExists = await _context.Patients.AnyAsync(p => p.Pesel == pesel);
            if (!patientExists)
            {
                return NotFound($"Pacjent o numerze PESEL {pesel} nie został znaleziony.");
            }

            var requestedTo = request.To ?? DateTime.MaxValue;

            var availableBed = await _context.Beds
                .Include(b => b.BedAssignments)
                .Where(b => b.BedType.Name == request.BedType && b.Room.Ward.Name == request.Ward)
                .FirstOrDefaultAsync(b => !b.BedAssignments.Any(ba => 
                    ba.From < requestedTo && 
                    (ba.To ?? DateTime.MaxValue) > request.From
                ));

            if (availableBed == null)
            {
                return NotFound($"Nie znaleziono wolnego łóżka typu '{request.BedType}' na oddziale '{request.Ward}' we wskazanym terminie od {request.From:yyyy-MM-dd HH:mm}.");
            }

            var newAssignment = new BedAssignment
            {
                PatientPesel = pesel,
                BedId = availableBed.Id,
                From = request.From,
                To = request.To
            };

            _context.BedAssignments.Add(newAssignment);
            await _context.SaveChangesAsync();

            return StatusCode(201, "Łóżko zostało pomyślnie przypisane pacjentowi.");
        }
    }
}