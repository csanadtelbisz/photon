using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Threading;
using Photon.App.Services;
using Photon.App.ViewModels;

namespace Photon.App.Views;

public partial class MapTab : UserControl
{
    private bool _ready;
    private MapTabViewModel? _viewModel;
    private System.ComponentModel.PropertyChangedEventHandler? _vmChanged;

    public MapTab()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        MapWebView.NavigationCompleted += (_, _) =>
        {
            _ready = true;
            UpdateMap();
        };
        MapWebView.WebMessageReceived += (_, e) => OnWebMessage(e.Body ?? "");
        MapWebView.NavigateToString("""
            <!doctype html><html><head><meta name="viewport" content="width=device-width,initial-scale=1"><link href="https://unpkg.com/maplibre-gl@5.6.2/dist/maplibre-gl.css" rel="stylesheet"><script src="https://unpkg.com/maplibre-gl@5.6.2/dist/maplibre-gl.js"></script><style>
            html,body,#map{height:100%;margin:0}body{font:12px sans-serif}.maplibregl-ctrl-attrib{font-size:10px}
            .photo-marker{width:100px;height:112px;display:flex;align-items:flex-start;justify-content:center;position:relative;cursor:pointer}
            .photo-marker img{box-sizing:border-box;width:100px;height:100px;object-fit:cover;border:3px solid white;border-radius:8px;box-shadow:0 2px 8px #0008;background:#444}
            .photo-marker:after{content:'';position:absolute;left:40px;top:99px;border-left:10px solid transparent;border-right:10px solid transparent;border-top:13px solid white}
            </style></head><body><div id="map"></div><script>
            let map, marker, styleId, dotEventsBound=false, dotClickHandled=false, initRetries=0, selectionVersion=0, centering=null, styleVersion=0;
            let dots=[], visiblePanelPaths=[], selected={lat:null,lon:null,image:null,path:null};
            function send(value){if(window.invokeCSharpAction) window.invokeCSharpAction(JSON.stringify(value));}
            document.addEventListener('keydown',e=>{
              if(e.ctrlKey||e.altKey||e.metaKey)return;
              const panels={i:'info',e:'exif',p:'preview',h:'histogram'};const key=e.key.toLowerCase();
              if(panels[key]){e.preventDefault();e.stopPropagation();send({type:'panel',id:panels[key]});}
              else if(key==='f'&&selected.path){e.preventDefault();e.stopPropagation();send({type:'open',path:selected.path});}
            },true);
            function getStyle(provider,key){
              if(provider==='OpenFreeMap') return ['https://tiles.openfreemap.org/styles/liberty','ofm'];
              let tiles, attribution;
              if(provider==='OpenStreetMap'){tiles=['https://tile.openstreetmap.org/{z}/{x}/{y}.png']; attribution='© OpenStreetMap contributors';}
              else if(provider==='OpenTopoMap'){tiles=['https://tile.opentopomap.org/{z}/{x}/{y}.png']; attribution='© OpenStreetMap contributors, SRTM | © OpenTopoMap';}
              else {tiles=['https://api.mapy.com/v1/maptiles/basic/256/{z}/{x}/{y}?apikey='+encodeURIComponent(key)]; attribution='© Seznam.cz, a.s. and contributors';}
              return [{version:8,sources:{base:{type:'raster',tiles:tiles,tileSize:256,attribution:attribution}},layers:[{id:'base',type:'raster',source:'base'}]},provider+key];
            }
            function features(){return {type:'FeatureCollection',features:dots.map(p=>({type:'Feature',properties:{path:p.path,panel:p.panelPath},geometry:{type:'Point',coordinates:[p.longitude,p.latitude]}}))};}
            function updateLayers(){
              if(!map.isStyleLoaded()){map.once('idle',updateLayers);updateMarker();return;}
              if(map.getSource('photos')) map.getSource('photos').setData(features());
              else map.addSource('photos',{type:'geojson',data:features()});
              if(!map.getLayer('photo-dots')) map.addLayer({id:'photo-dots',type:'circle',source:'photos',paint:{'circle-radius':5,'circle-color':'#e3342f','circle-stroke-color':'#fff','circle-stroke-width':1.5}});
              map.setFilter('photo-dots',['in',['get','panel'],['literal',visiblePanelPaths]]);
              if(!dotEventsBound){
                map.on('click','photo-dots',e=>{e.preventDefault();dotClickHandled=true;setTimeout(()=>dotClickHandled=false,0);const p=e.features&&e.features[0];if(!p)return;const xy=p.geometry.coordinates;send({type:'select',path:p.properties.path});});
                dotEventsBound=true;
              }
              updateMarker();
            }
            function updateMarker(){
              if(!map)return;
              if(marker){marker.remove();marker=null;}
              if(selected.lat!=null&&selected.lon!=null){
                const el=document.createElement('div');el.className='photo-marker';
                const img=document.createElement('img');img.src=selected.image||'';el.appendChild(img);
                el.addEventListener('click',e=>{e.stopPropagation();send({type:'open',path:selected.path});});
                marker=new maplibregl.Marker({element:el,anchor:'bottom'}).setLngLat([selected.lon,selected.lat]).addTo(map);
              }
              keepSelectedMarkerVisible();
            }
            function keepSelectedMarkerVisible(){
              if(!map||!selected.path||selected.lat==null||selected.lon==null)return;
              const path=selected.path;
              if(centering===path)return;
              if(map.isEasing())map.stop();
              const p=map.project([selected.lon,selected.lat]),s=map.getContainer();
              if(p.x-50>=0&&p.x+50<=s.clientWidth&&p.y-112>=0&&p.y<=s.clientHeight)return;
              const center=map.unproject([p.x,p.y-56]);
              centering=path;
              map.once('moveend',()=>{if(centering===path)centering=null;});
              map.easeTo({center:[center.lng,center.lat],duration:250});
            }
            function setPhotos(rows){dots=rows||[];updateLayers();}
            function setVisiblePanels(paths){visiblePanelPaths=paths||[];if(map&&map.getLayer('photo-dots'))map.setFilter('photo-dots',['in',['get','panel'],['literal',visiblePanelPaths]]);}
            function setSelection(lat,lon,image,path){selectionVersion++;selected={lat:lat,lon:lon,image:image,path:path};updateMarker();}
            function applyStyle(style){const version=++styleVersion;styleId=style[1];dotEventsBound=false;map.setStyle(style[0]);map.once('style.load',()=>{if(version===styleVersion)updateLayers();});}
            function setProvider(provider,key){const style=getStyle(provider,key);if(map&&styleId!==style[1])applyStyle(style);}
            function init(provider,key,lat,lon,image,path,photos,panels,camera){
              if(typeof maplibregl==='undefined'){if(initRetries++<100)setTimeout(()=>init(provider,key,lat,lon,image,path,photos,panels,camera),100);return;}
              initRetries=0;
              dots=photos||[];visiblePanelPaths=panels||[];if(selectionVersion===0)selected={lat:lat,lon:lon,image:image,path:path};
              const style=getStyle(provider,key);
              if(!map){
                map=new maplibregl.Map({container:'map',style:style[0],center:[camera[0],camera[1]],zoom:camera[2],bearing:camera[3],pitch:camera[4]});
                styleId=style[1];map.addControl(new maplibregl.NavigationControl());
                map.on('load',updateLayers);
                map.on('moveend',()=>{const c=map.getCenter();send({type:'camera',longitude:c.lng,latitude:c.lat,zoom:map.getZoom(),bearing:map.getBearing(),pitch:map.getPitch()});});
                map.on('click',()=>{if(dotClickHandled){dotClickHandled=false;return;}send({type:'deselect'});});
              } else if(styleId!==style[1]){
                applyStyle(style);
              } else updateLayers();
            }
            </script></body></html>
            """);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel is not null && _vmChanged is not null) _viewModel.PropertyChanged -= _vmChanged;
        if (DataContext is MapTabViewModel vm)
        {
            _viewModel = vm;
            _vmChanged = (_, change) => Dispatcher.UIThread.Post(() => OnViewModelChanged(change.PropertyName));
            vm.PropertyChanged += _vmChanged;
            UpdateMap();
        }
    }

    private void OnViewModelChanged(string? property)
    {
        if (!_ready || DataContext is not MapTabViewModel vm) return;
        switch (property)
        {
            case nameof(MapTabViewModel.Photos):
                RunScript($"setPhotos({JsonSerializer.Serialize(vm.Photos.Select(p => new { path = p.Path, panelPath = p.PanelPath, latitude = p.Latitude, longitude = p.Longitude }))})");
                break;
            case nameof(MapTabViewModel.VisiblePanelPaths):
                RunScript($"setVisiblePanels({JsonSerializer.Serialize(vm.VisiblePanelPaths)})");
                break;
            case nameof(MapTabViewModel.Latitude):
            case nameof(MapTabViewModel.Longitude):
            case nameof(MapTabViewModel.CurrentPath):
            case nameof(MapTabViewModel.ThumbnailDataUrl):
                RunScript($"setSelection({JsonSerializer.Serialize(vm.Latitude)},{JsonSerializer.Serialize(vm.Longitude)},{JsonSerializer.Serialize(vm.ThumbnailDataUrl)},{JsonSerializer.Serialize(vm.CurrentPath)})");
                break;
            case nameof(MapTabViewModel.Provider):
            case nameof(MapTabViewModel.ApiKey):
                RunScript($"setProvider({JsonSerializer.Serialize(vm.Provider)},{JsonSerializer.Serialize(vm.ApiKey)})");
                break;
        }
    }

    private async void UpdateMap()
    {
        if (!_ready || DataContext is not MapTabViewModel vm) return;
        var camera = new[] { vm.CameraLongitude, vm.CameraLatitude, vm.CameraZoom, vm.CameraBearing, vm.CameraPitch };
        var photos = vm.Photos.Select(p => new { path = p.Path, panelPath = p.PanelPath, latitude = p.Latitude, longitude = p.Longitude }).ToList();
        var args = JsonSerializer.Serialize(new object?[]
            { vm.Provider, vm.ApiKey, vm.Latitude, vm.Longitude, vm.ThumbnailDataUrl, vm.CurrentPath, photos, vm.VisiblePanelPaths, camera });
        try
        {
            await MapWebView.InvokeScript($"init(...{args})");
            await MapWebView.InvokeScript($"setSelection({JsonSerializer.Serialize(vm.Latitude)},{JsonSerializer.Serialize(vm.Longitude)},{JsonSerializer.Serialize(vm.ThumbnailDataUrl)},{JsonSerializer.Serialize(vm.CurrentPath)})");
        }
        catch (InvalidOperationException) { }
    }

    private async void RunScript(string script)
    {
        try { await MapWebView.InvokeScript(script); }
        catch (InvalidOperationException) { }
    }

    private void OnWebMessage(string body)
    {
        if (DataContext is not MapTabViewModel vm) return;
        try
        {
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            switch (root.GetProperty("type").GetString())
            {
                case "camera":
                    vm.SetCamera(root.GetProperty("longitude").GetDouble(), root.GetProperty("latitude").GetDouble(),
                        root.GetProperty("zoom").GetDouble(), root.GetProperty("bearing").GetDouble(), root.GetProperty("pitch").GetDouble());
                    break;
                case "select":
                    AppServicesFrom(vm)?.SelectMapPhoto(root.GetProperty("path").GetString() ?? "");
                    break;
                case "open":
                    AppServicesFrom(vm)?.OpenMapPhoto(root.GetProperty("path").GetString() ?? "");
                    break;
                case "deselect":
                    AppServicesFrom(vm)?.DeselectMapPhoto();
                    break;
                case "panel":
                    AppServicesFrom(vm)?.RequestMainPanel(root.GetProperty("id").GetString() ?? "");
                    break;
            }
        }
        catch (JsonException) { }
    }

    private static AppServices? AppServicesFrom(MapTabViewModel vm) => vm.Services;
}
