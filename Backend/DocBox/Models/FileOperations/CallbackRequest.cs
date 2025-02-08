namespace DocBox.Models.CallbackRequest
{
    public class CallbackRequest
    {
        public int Status { get; set; }
        public string Url { get; set; }
        public string Key { get; set; }
        public string Token { get; set; }
        public List<string> Users { get; set; }
        public List<Action> Actions { get; set; }

        public string ChangesUrl { get; set; }
    }

    public class Action
    {
        public int Type { get; set; }
        public string UserId { get; set; }
    }
}
