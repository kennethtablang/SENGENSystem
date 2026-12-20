using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Registration
{
    /// <summary>
    /// Regular or irregular (FR-ENL-25). The school's rule: an <b>irregular</b> student is a transferee, whose
    /// subjects come from the Registrar's credit evaluation instead of following one block. Everyone else is
    /// regular, including a student who has to take a failed subject again. This is the only place that decides it.
    /// </summary>
    internal static class StudentStanding
    {
        public static bool IsIrregular(StudentRegistration student) => student.StudentType == StudentType.Transferee;
    }
}
