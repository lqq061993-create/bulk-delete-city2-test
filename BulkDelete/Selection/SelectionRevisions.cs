namespace BulkDelete
{
    internal sealed class SelectionRevisions
    {
        public int Displayed { get; private set; }
        public int Pending { get; private set; }

        public void ChangeSelection()
        {
            Pending++;
            Displayed++;
        }

        public void ChangePreview() => Displayed++;
    }
}
