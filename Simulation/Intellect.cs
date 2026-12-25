namespace Resanagia;

public enum Intellect { 無し, 低い, 人間並み, 高い }

public partial class Actor
{
    // Tactical judgement is independent of the trainable 知力 attribute.
    public Intellect Wits = Intellect.人間並み;
}
