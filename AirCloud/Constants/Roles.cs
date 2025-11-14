namespace AirCloud.Constants
{
    public static class Roles
    {
        public const int UserId = 1;
        public const int AdminId = 2;
      

        public const string UserName = "User";
        public const string AdminName = "Admin";

        public static string GetNameById(int roleId) => roleId switch
        {
            UserId => UserName,
            AdminId => AdminName,
            _ => UserName
        };
    }
}