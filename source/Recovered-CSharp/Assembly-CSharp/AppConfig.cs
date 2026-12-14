public class AppConfig
{
	public enum BuildEnum
	{
		Release,
		Debug
	}

	public enum GameModeEnum
	{
		Auto = 0,
		Normal = 1,
		Hardcore = 2,
		Extreme = 4
	}

	public enum PlatformEnum
	{
		None = 0,
		AndroidGoogle = 1001,
		AndroidAmazon = 1002,
		AndroidOuya = 1003,
		AndroidiDTGV = 1004,
		AndroidAmazonTV = 1005,
		iOS = 2001,
		MacOS = 2002,
		WindowPhone8 = 3001,
		Windows8 = 3002
	}

	public enum PrefEnum
	{
		Keep,
		Clear
	}

	public enum CheatEnum
	{
		None,
		UnlockLevels
	}

	public static BuildEnum Build => BuildEnum.Release;

	public static GameModeEnum GameMode => GameModeEnum.Auto;

	public static PlatformEnum Platform => PlatformEnum.AndroidGoogle;

	public static PrefEnum Preferences => PrefEnum.Keep;

	public static CheatEnum Cheats => CheatEnum.None;
}
