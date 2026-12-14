using UnityEngine;

public class InputNearby : InputBase
{
	public override void Update()
	{
		for (int i = 0; i < MyEventHandler.keyStates.Length; i++)
		{
			MyEventHandler.keyLast[i] = MyEventHandler.keyStates[i];
		}
	}

	public override bool GetKeyDown(KeyCode Key)
	{
		return Key switch
		{
			KeyCode.LeftArrow => MyEventHandler.keyStates[0] && !MyEventHandler.keyLast[0], 
			KeyCode.UpArrow => MyEventHandler.keyStates[1] && !MyEventHandler.keyLast[1], 
			KeyCode.RightArrow => MyEventHandler.keyStates[2] && !MyEventHandler.keyLast[2], 
			KeyCode.DownArrow => MyEventHandler.keyStates[3] && !MyEventHandler.keyLast[3], 
			KeyCode.X => MyEventHandler.keyStates[4] && !MyEventHandler.keyLast[4], 
			KeyCode.W => MyEventHandler.keyStates[5] && !MyEventHandler.keyLast[5], 
			KeyCode.Escape => MyEventHandler.keyStates[6] && !MyEventHandler.keyLast[6], 
			_ => UnityEngine.Input.GetKeyDown(Key), 
		};
	}

	public override bool GetKeyUp(KeyCode Key)
	{
		return Key switch
		{
			KeyCode.LeftArrow => !MyEventHandler.keyStates[0] && MyEventHandler.keyLast[0], 
			KeyCode.UpArrow => !MyEventHandler.keyStates[1] && MyEventHandler.keyLast[1], 
			KeyCode.RightArrow => !MyEventHandler.keyStates[2] && MyEventHandler.keyLast[2], 
			KeyCode.DownArrow => !MyEventHandler.keyStates[3] && MyEventHandler.keyLast[3], 
			KeyCode.X => !MyEventHandler.keyStates[4] && MyEventHandler.keyLast[4], 
			KeyCode.W => !MyEventHandler.keyStates[5] && MyEventHandler.keyLast[5], 
			KeyCode.Escape => !MyEventHandler.keyStates[6] && MyEventHandler.keyLast[6], 
			_ => UnityEngine.Input.GetKeyUp(Key), 
		};
	}

	public override bool GetKey(KeyCode Key)
	{
		return Key switch
		{
			KeyCode.LeftArrow => MyEventHandler.keyStates[0], 
			KeyCode.UpArrow => MyEventHandler.keyStates[1], 
			KeyCode.RightArrow => MyEventHandler.keyStates[2], 
			KeyCode.DownArrow => MyEventHandler.keyStates[3], 
			KeyCode.X => MyEventHandler.keyStates[4], 
			KeyCode.W => MyEventHandler.keyStates[5], 
			KeyCode.Escape => MyEventHandler.keyStates[6], 
			_ => UnityEngine.Input.GetKey(Key), 
		};
	}
}
