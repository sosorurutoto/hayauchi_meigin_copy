using UnityEngine;

namespace Hayauchi
{
    public sealed class ButtonSE : MonoBehaviour
    {
        [SerializeField] private AudioSource sfxSource;
        [SerializeField] private AudioClip clickSE;

        public void Play()
        {
            if (sfxSource && clickSE)
                sfxSource.PlayOneShot(clickSE);
        }
    }
}
