package local.lx04.panel;
import android.app.Activity;
import android.content.Intent;
import android.graphics.*;
import android.view.*;
import android.os.Bundle;
import java.net.*;
import java.io.*;
import java.util.concurrent.*;
import org.json.JSONObject;
public class Panel extends Activity {
  Board board;
  ScheduledExecutorService worker;
  volatile int port;
  public void onCreate(Bundle b){
    super.onCreate(b);port=getIntent().getIntExtra("port",0);
    getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
    board=new Board();setContentView(board);
  }
  public void onBackPressed(){}
  protected void onNewIntent(Intent i){super.onNewIntent(i);port=i.getIntExtra("port",port);}
  public void onWindowFocusChanged(boolean focus){super.onWindowFocusChanged(focus);if(focus)board.setSystemUiVisibility(5894);}
  protected void onResume(){
    super.onResume();
    worker=Executors.newSingleThreadScheduledExecutor();
    worker.scheduleWithFixedDelay(new Runnable(){public void run(){poll();}},0,1,TimeUnit.SECONDS);
  }
  protected void onPause(){worker.shutdownNow();super.onPause();}
  void poll(){
    JSONObject obj=null;
    if(port>0&&port<65536)try {
      HttpURLConnection c=(HttpURLConnection)new URL("http://127.0.0.1:"+port+"/data").openConnection(Proxy.NO_PROXY);
      c.setConnectTimeout(1200);c.setReadTimeout(1500);c.setInstanceFollowRedirects(false);
      try(BufferedReader r=new BufferedReader(new InputStreamReader(c.getInputStream(),"UTF-8"))){
        obj=new JSONObject(r.readLine());
      }finally{c.disconnect();}
    }catch(Exception ignored){}
    final JSONObject data=obj;
    runOnUiThread(new Runnable(){public void run(){board.update(data);}});
  }
  class Board extends View {
    Paint p=new Paint(Paint.ANTI_ALIAS_FLAG);
    int white=0xfff4f7fc,dim=0xffa2b4c9,green=0xff56e4c6,blue=0xff85b8ff;
    int[] loads={-1,-1},temps={-1,-1};
    int[][] hist=new int[2][60];int samples;
    String[] names={"Ryzen 7 9800X3D","RTX 5080"};
    long stamp,received;boolean live;
    String clock="--:--:--";
    Board(){super(Panel.this);}
    void update(JSONObject d){
      long t=d==null?0:d.optLong("ts",0);
      if(t>0&&t!=stamp){
        stamp=t;received=android.os.SystemClock.elapsedRealtime();
        live=true;
        for(int j=0;j<2;j++){
          String k=j==0?"c":"g";
          loads[j]=d.optInt(k+"l",-1);temps[j]=d.optInt(k+"t",-1);
          names[j]=d.optString(k+"pu",names[j]).replace("AMD ","");
          hist[j][samples%60]=loads[j];
        }
        samples++;
      }
      if(android.os.SystemClock.elapsedRealtime()-received>7000)live=false;
      if(live)clock=new java.text.SimpleDateFormat("HH:mm:ss",java.util.Locale.US).format(new java.util.Date(stamp*1000+android.os.SystemClock.elapsedRealtime()-received));
      invalidate();
    }
    void text(Canvas c,String s,float x,float y,float size,int color,boolean bold,boolean right){
      p.setStyle(Paint.Style.FILL);p.setColor(color);p.setTextSize(size);
      p.setTypeface(Typeface.create("sans-serif",bold?Typeface.BOLD:Typeface.NORMAL));
      p.setTextAlign(right?Paint.Align.RIGHT:Paint.Align.LEFT);
      c.drawText(s,x,y,p);
    }
    void rect(Canvas c,float x,float y,float w,float h,float radius,int color){
      p.setStyle(Paint.Style.FILL);p.setColor(color);c.drawRoundRect(x,y,x+w,y+h,radius,radius,p);
    }
    protected void onDraw(Canvas c){
      c.drawColor(0xff090f19);c.save();c.scale(getWidth()/800f,getHeight()/480f);
      text(c,"硬件监控",26,48,28,white,true,false);
      text(c,live?clock:"--:--:--",774,49,30,white,true,true);
      for(int j=0;j<2;j++){
        int x=24+j*384,color=j==0?green:blue;
        rect(c,x,73,368,341,21,0xff142031);
        text(c,j==0?"CPU":"GPU",x+22,119,31,color,true,false);
        text(c,names[j],x+346,117,20,dim,false,true);
        int t=live?temps[j]:-1,v=live?loads[j]:-1;
        String temp=t<0?"—":Integer.toString(t);
        text(c,temp,x+19,227,105,white,true,false);
        float w=p.measureText(temp);
        text(c,"°C",x+26+w,222,39,color,false,false);
        text(c,"占用率",x+23,282,23,dim,false,false);
        text(c,v<0?"—":v+"%",x+346,283,40,white,true,true);
        rect(c,x+22,301,324,12,6,0xff2b3b50);
        if(v>0)rect(c,x+22,301,324*Math.min(v,100)/100f,12,6,color);
        for(int a=0;a<3;a++)rect(c,x+22,337+a*28,324,1,0,0xff253449);
        if(live){
          Path path=new Path();boolean prev=false;
          for(int a=0;a<60;a++){
            int idx=samples-60+a;int val=idx<0?-1:hist[j][idx%60];
            if(val<0){prev=false;continue;}
            float xx=x+22+a*324f/59,yy=393-val*.56f;
            if(prev)path.lineTo(xx,yy);else path.moveTo(xx,yy);
            prev=true;
          }
          p.setColor(color);p.setStyle(Paint.Style.STROKE);p.setStrokeWidth(3);c.drawPath(path,p);
        }
      }
      int status=live?green:0xffffb564;
      rect(c,27,443,12,12,6,status);
      text(c,live?"USB 已连接":"等待电脑数据",49,457,20,status,false,false);
      if(live&&temps[0]<0)text(c,"CPU 温度未接入",774,457,19,dim,false,true);
      c.restore();
    }
  }
}

