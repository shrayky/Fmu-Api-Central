using Domain.Entitys.Interfaces;

namespace Domain.Entitys
{
    public class UserEntity: IHaveStringId
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;

        /// <summary>
        /// Пустой список не скрывает организации: учётка без поля видит все.
        /// </summary>
        public List<string> OrganizationIds { get; set; } = [];

        /// <summary>
        /// Пустой список не скрывает группы. Непустой прячет инстанс без группы.
        /// </summary>
        public List<string> InstanceGroupIds { get; set; } = [];

        public bool MustChangePassword { get; set; }
    }
}
