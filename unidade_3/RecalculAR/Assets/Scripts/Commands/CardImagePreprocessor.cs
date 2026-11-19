using UnityEngine;

public static class CardImagePreprocessor
{
    public static float[] Prepare(Color32[] pixels,int frameWidth,int frameHeight,out float scale,out float padX,out float padY)
    {
        const int Size=640;
            scale=Mathf.Min((float)Size/frameWidth,(float)Size/frameHeight);
            int resizedW=Mathf.RoundToInt(frameWidth*scale),resizedH=Mathf.RoundToInt(frameHeight*scale);
            padX=Mathf.Floor((Size-resizedW)*.5f); padY=Mathf.Floor((Size-resizedH)*.5f);
            var values=new float[3*Size*Size];
            for(int y=0;y<Size;y++) for(int x=0;x<Size;x++) {
                Color c=new Color(114/255f,114/255f,114/255f);
                if(x>=padX && x<padX+resizedW && y>=padY && y<padY+resizedH) {
                    float sx=Mathf.Clamp((x-padX+.5f)*frameWidth/resizedW-.5f,0,frameWidth-1);
                    float sy=Mathf.Clamp((y-padY+.5f)*frameHeight/resizedH-.5f,0,frameHeight-1);
                    int x0=Mathf.FloorToInt(sx),y0=Mathf.FloorToInt(sy),x1=Mathf.Min(x0+1,frameWidth-1),y1=Mathf.Min(y0+1,frameHeight-1);
                    var top=Color.Lerp(pixels[(frameHeight-1-y0)*frameWidth+x0],pixels[(frameHeight-1-y0)*frameWidth+x1],sx-x0);
                    var bottom=Color.Lerp(pixels[(frameHeight-1-y1)*frameWidth+x0],pixels[(frameHeight-1-y1)*frameWidth+x1],sx-x0);
                    c=Color.Lerp(top,bottom,sy-y0);
                }
                int index=y*Size+x; values[index]=c.r; values[Size*Size+index]=c.g; values[2*Size*Size+index]=c.b;
            }
        return values;
    }
}
