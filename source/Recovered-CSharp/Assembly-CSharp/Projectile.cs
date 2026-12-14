using System;
using UnityEngine;

public class Projectile : BaseSpawnable
{
	private float gravity = 600f;

	private float life;

	private Vector2 vel;

	public GameObject mAnim;

	private bool destroyMe;

	public void setProjectile(Vector3 pos, float angle, float force)
	{
		transform.parent = GameManager.Instance.panelGame.transform;
		transform.localPosition = new Vector3(pos.x, pos.y, -500f);
		transform.localScale = Vector3.one;
		vel = new Vector2(Mathf.Cos(angle * ((float)Math.PI / 180f)) * force, Mathf.Sin(angle * ((float)Math.PI / 180f)) * force);
		destroyMe = false;
		life = 3f;
	}

	private void Update()
	{
		if (GameManager.Instance.Status != GameManager.RUNNING || Deleted)
		{
			return;
		}
		float deltaTime = Time.deltaTime;
		Vector3 localPosition = transform.localPosition;
		localPosition.y += (0f - gravity) * deltaTime * deltaTime / 2f + vel.y * deltaTime;
		vel.y += (0f - gravity) * deltaTime;
		localPosition.x += vel.x * deltaTime;
		transform.localPosition = localPosition;
		transform.eulerAngles = new Vector3(0f, 0f, 57.29578f * Mathf.Atan2(vel.y, vel.x));
		life -= Time.deltaTime;
		if (life < 0f)
		{
			Deleted = true;
			return;
		}
		if (Mathf.Abs(transform.localPosition.x - GameManager.Instance.Player1.transform.localPosition.x) < 30f && Mathf.Abs(transform.localPosition.y - GameManager.Instance.Player1.transform.localPosition.y) < 30f)
		{
			GameManager.Instance.Player1.laMort();
			Deleted = true;
		}
		if (destroyMe)
		{
			Deleted = true;
		}
	}

	public void OnTriggerEnter(Collider c)
	{
		destroyMe = true;
	}
}
