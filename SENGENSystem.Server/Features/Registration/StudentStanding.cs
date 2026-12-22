using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Registration
{
    /// <summary>
    /// Regular or irregular (FR-ENL-25). The school's rule: an <b>irregular</b> student is a transferee, whose
    /// subjects come from the Registrar's credit evaluation instead of following one block, and, the same way, a
    /// shiftee (FR-SIS-22), credited for what they passed in their old course. Everyone else is regular, including
    /// a student who has to take a failed subject again. This is the only place that decides it.
    /// </summary>
    internal static class StudentStanding
    {
        /// <summary>A transferee or a shiftee: their subjects come from a credit evaluation, which comes before enlisting.</summary>
        public static bool NeedsCreditEvaluation(StudentRegistration student) =>
            student.StudentType == StudentType.Transferee || student.ShiftedFromProgram != null;

        public static bool IsIrregular(StudentRegistration student) => NeedsCreditEvaluation(student);

        /// <summary>"Transferee", "Shiftee from ITP" or "New student", for pages and printouts.</summary>
        public static string RouteLabel(StudentRegistration student) =>
            student.ShiftedFromProgram is { } from ? $"Shiftee from {from}"
            : student.StudentType == StudentType.Transferee ? "Transferee" : "New student";
    }
}
