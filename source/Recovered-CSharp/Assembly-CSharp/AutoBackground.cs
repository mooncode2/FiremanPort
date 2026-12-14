using UnityEngine;

[ExecuteInEditMode]
public class AutoBackground : MonoBehaviour
{
	protected Color _color = Color.white;

	protected Material _material;

	protected Vector3[] _vertices;

	protected Vector3[] _normals;

	protected Vector2[] _uvs;

	protected int[] _tris;

	protected Color[] _cols;

	protected Mesh _mesh;

	protected MeshFilter _mf;

	protected MeshRenderer _mr;

	protected bool _update = true;

	protected int _width;

	protected int _height;

	protected float _vsx;

	protected float _vex;

	protected float _vsy;

	protected float _vey;

	protected float _forcedWidth;

	protected float _forcedHeight;

	[SerializeField]
	protected Camera _camera;

	[SerializeField]
	protected Shader _shader;

	[SerializeField]
	protected Texture2D _texture;

	[SerializeField]
	protected UIRoot _uiroot;

	public Camera CurrentCamera
	{
		get
		{
			return _camera;
		}
		set
		{
			if (!(_camera == value))
			{
				_camera = value;
				_update = true;
			}
		}
	}

	public UIRoot CurrentUIRoot
	{
		get
		{
			return _uiroot;
		}
		set
		{
			if (!(_uiroot == value))
			{
				_uiroot = value;
				_update = true;
			}
		}
	}

	public Texture2D CurrentTexture
	{
		get
		{
			return _texture;
		}
		set
		{
			if (!(_texture == value))
			{
				_texture = value;
				_update = true;
			}
		}
	}

	public Shader CurrentShader
	{
		get
		{
			return _shader;
		}
		set
		{
			if (!(_shader == value))
			{
				_shader = value;
				_update = true;
			}
		}
	}

	public bool HasUpdate => _update;

	public void Start()
	{
		_tris = new int[6] { 0, 1, 2, 2, 3, 0 };
		_vertices = new Vector3[4];
		_uvs = new Vector2[4];
		_cols = new Color[4];
		_normals = new Vector3[4]
		{
			new Vector3(0f, 0f, 1f),
			new Vector3(0f, 0f, 1f),
			new Vector3(0f, 0f, 1f),
			new Vector3(0f, 0f, 1f)
		};
		_mesh = new Mesh();
		_mf = gameObject.GetComponent<MeshFilter>();
		_mr = gameObject.GetComponent<MeshRenderer>();
		if (_mf == null)
		{
			_mf = gameObject.AddComponent<MeshFilter>();
		}
		if (_mr == null)
		{
			_mr = gameObject.AddComponent<MeshRenderer>();
		}
		_mr.receiveShadows = false;
		_mr.castShadows = false;
		_update = true;
	}

	public void Invalidate()
	{
		_update = true;
	}

	public void Update()
	{
		if (_update)
		{
			Apply();
			_update = false;
		}
	}

	public void Apply()
	{
		if (_camera != null && _texture != null && _shader != null && _uiroot != null)
		{
			_material = new Material(_shader);
			_material.SetTexture("_MainTex", _texture);
			createMesh(1f, 1f);
		}
	}

	private void createMesh(float w, float h)
	{
		Texture texture = _texture;
		_width = texture.width;
		_height = texture.height;
		float x = 0f;
		float y = 0f;
		float x2 = 1f;
		float y2 = 1f;
		w = 1f;
		h = 1f;
		float num = w * 0.5f;
		_vsx = 0f - num;
		_vex = num;
		float num2 = h * 0.5f;
		_vsy = 0f - num2;
		_vey = num2;
		ref Vector3 reference = ref _vertices[0];
		reference = new Vector3(_vsx, _vey);
		ref Vector3 reference2 = ref _vertices[1];
		reference2 = new Vector3(_vex, _vey);
		ref Vector3 reference3 = ref _vertices[2];
		reference3 = new Vector3(_vex, _vsy);
		ref Vector3 reference4 = ref _vertices[3];
		reference4 = new Vector3(_vsx, _vsy);
		ref Vector2 reference5 = ref _uvs[0];
		reference5 = new Vector2(x, y);
		ref Vector2 reference6 = ref _uvs[1];
		reference6 = new Vector2(x2, y);
		ref Vector2 reference7 = ref _uvs[2];
		reference7 = new Vector2(x2, y2);
		ref Vector2 reference8 = ref _uvs[3];
		reference8 = new Vector2(x, y2);
		ref Color reference9 = ref _cols[0];
		reference9 = _color;
		ref Color reference10 = ref _cols[1];
		reference10 = _color;
		ref Color reference11 = ref _cols[2];
		reference11 = _color;
		ref Color reference12 = ref _cols[3];
		reference12 = _color;
		_mesh.Clear();
		_mesh.vertices = _vertices;
		_mesh.normals = _normals;
		_mesh.uv = _uvs;
		_mesh.triangles = _tris;
		_mesh.colors = _cols;
		_mr.sharedMaterial = _material;
		_mf.sharedMesh = _mesh;
		_update = false;
	}
}
