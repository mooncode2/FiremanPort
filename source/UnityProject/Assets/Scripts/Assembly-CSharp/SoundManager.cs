using UnityEngine;

public class SoundManager : MonoBehaviour
{
	private static SoundManager ins;

	private SoundManager()
	{
	}

	private void Awake()
	{
		if (ins != null && ins != this)
		{
			Object.Destroy(this);
			Object.Destroy(gameObject);
		}
		else
		{
			ins = this;
			Object.DontDestroyOnLoad(this);
			AudioPlayerEx.Initialize(gameObject);
		}
	}

	private void FixedUpdate()
	{
		AudioPlayerEx.FixedUpdate();
	}
}
