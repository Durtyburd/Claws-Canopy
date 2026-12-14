#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
namespace ClawCanopy.Prototype
{
    // Used only by SaveCheck. Never bind a real socket.
    public sealed class FailedBindTransport : kcp2k.KcpTransport
    {
        internal bool attempted, stopped;

        public override void ServerStart()
        {
            attempted = true;
            throw new System.IO.IOException("Simulated host bind failure");
        }

        public override void ServerStop()
        {
            stopped = true;
            base.ServerStop();
        }
    }
}
#endif
