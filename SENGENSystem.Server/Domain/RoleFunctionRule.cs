namespace SENGENSystem.Server.Domain
{
    /// <summary>
    /// One tick an admin changed on the Role access page: a role gained or lost a function. Only what differs
    /// from the built-in roles is stored, so a function added later starts with its own defaults.
    /// </summary>
    public class RoleFunctionRule
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        /// <summary>The page's address, such as <c>/approvals</c> (see <c>RoleFunctions</c>).</summary>
        public required string Function { get; set; }

        public UserRole Role { get; set; }

        public bool Allowed { get; set; }
    }
}
