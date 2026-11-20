import numpy as np
def dirs(w,h):
    u=(np.arange(w)+0.5)/w; v=(np.arange(h)+0.5)/h
    yaw=(u*2-1)*np.pi; pitch=(0.5-v)*np.pi
    yaw,pitch=np.meshgrid(yaw,pitch)
    return np.stack([np.cos(pitch)*np.sin(yaw),np.sin(pitch),np.cos(pitch)*np.cos(yaw)],-1)
def rotate(img,R,w=None,h=None):
    """输出像素方向 d_out（输出坐标系），源方向 = R @ d_out，采样源图。"""
    H,W=img.shape[:2]; w=w or W; h=h or H
    d=dirs(w,h)@R.T
    yaw=np.arctan2(d[...,0],d[...,2]); pitch=np.arcsin(np.clip(d[...,1],-1,1))
    x=((yaw/np.pi+1)/2*W).astype(int)%W; y=np.clip(((0.5-pitch/np.pi)*H).astype(int),0,H-1)
    return img[y,x]
