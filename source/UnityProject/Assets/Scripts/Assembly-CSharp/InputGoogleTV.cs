using UnityEngine;

public class InputGoogleTV : InputBase
{
	private static bool _leftArrow;

	private static bool _rightArrow;

	private static bool _upArrow;

	private static bool _downArrow;

	private static bool _lastLeftArrow;

	private static bool _lastRightArrow;

	private static bool _lastUpArrow;

	private static bool _lastDownArrow;

	public override void Update()
	{
		_lastLeftArrow = _leftArrow;
		_lastRightArrow = _rightArrow;
		_lastUpArrow = _upArrow;
		_lastDownArrow = _downArrow;
		_leftArrow = UnityEngine.Input.GetAxis("Horizontal") < 0f;
		_rightArrow = UnityEngine.Input.GetAxis("Horizontal") > 0f;
		_upArrow = UnityEngine.Input.GetAxis("Vertical") > 0f;
		_downArrow = UnityEngine.Input.GetAxis("Vertical") < 0f;
	}

	public override bool GetKeyDown(KeyCode Key)
	{
		return Key switch
		{
			KeyCode.LeftArrow => _leftArrow && !_lastLeftArrow, 
			KeyCode.RightArrow => _rightArrow && !_lastRightArrow, 
			KeyCode.UpArrow => _upArrow && !_lastUpArrow, 
			KeyCode.DownArrow => _downArrow && !_lastDownArrow, 
			KeyCode.X => UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton2), 
			KeyCode.W => UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton0), 
			_ => UnityEngine.Input.GetKeyDown(Key), 
		};
	}

	public override bool GetKeyUp(KeyCode Key)
	{
		return Key switch
		{
			KeyCode.LeftArrow => !_leftArrow && _lastLeftArrow, 
			KeyCode.RightArrow => !_rightArrow && _lastRightArrow, 
			KeyCode.UpArrow => !_upArrow && _lastUpArrow, 
			KeyCode.DownArrow => !_downArrow && _lastDownArrow, 
			KeyCode.X => UnityEngine.Input.GetKeyUp(KeyCode.JoystickButton2), 
			KeyCode.W => UnityEngine.Input.GetKeyUp(KeyCode.JoystickButton0), 
			_ => UnityEngine.Input.GetKeyUp(Key), 
		};
	}

	public override bool GetKey(KeyCode Key)
	{
		return Key switch
		{
			KeyCode.LeftArrow => _leftArrow, 
			KeyCode.RightArrow => _rightArrow, 
			KeyCode.UpArrow => _upArrow, 
			KeyCode.DownArrow => _downArrow, 
			KeyCode.X => UnityEngine.Input.GetKey(KeyCode.JoystickButton2), 
			KeyCode.W => UnityEngine.Input.GetKey(KeyCode.JoystickButton0), 
			_ => UnityEngine.Input.GetKey(Key), 
		};
	}
}
