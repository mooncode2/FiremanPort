using UnityEngine;

public class BubbleBlastBubble : Sprite
{
	public float velX;

	public float velY;

	public float life;

	public float angle;

	public override void Awake()
	{
		base.Awake();
		Atlas = GameManager.Instance.AtlasFire;
		SpriteName = "bubbleblast";
		ForcedHeight = 25f;
		ForcedWidth = 25f;
		life = 3f;
	}

	public override void Update()
	{
		life -= Time.deltaTime;
		if (life > 0f)
		{
			Alpha = life / 3f;
			angle += 30f * Time.deltaTime;
			transform.localRotation = Quaternion.Euler(0f, 0f, angle);
			transform.localPosition = new Vector3(transform.localPosition.x + velX * Time.deltaTime, transform.localPosition.y + velY * Time.deltaTime, transform.localPosition.z);
		}
		else
		{
			Object.Destroy(gameObject);
		}
		if (_update)
		{
			Apply();
		}
	}
}
