namespace ASKOE.Models
{
    public class DlmsAccessProfile
    {
        public int Level { get; set; }

        public string Name { get; set; }

        public int ClientAddress { get; set; }

        public DlmsAuthenticationMode Authentication { get; set; }

        public string Password { get; set; }

        public override string ToString()
        {
            return $"({Level}) {Name}";
        }
    }

    public enum DlmsAuthenticationMode
    {
        None,
        LLS,
        HLS
    }
}