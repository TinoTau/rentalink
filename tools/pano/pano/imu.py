"""从 insv 读取 IMU（陀螺仪、加速度计），以及旋转矩阵工具。"""
import numpy as np, telemetry_parser

def rotvec_to_mat(v):
    th=np.linalg.norm(v)
    if th<1e-12: return np.eye(3)
    k=v/th; K=np.array([[0,-k[2],k[1]],[k[2],0,-k[0]],[-k[1],k[0],0]])
    return np.eye(3)+np.sin(th)*K+(1-np.cos(th))*K@K

def load(path):
    imu=telemetry_parser.Parser(path).normalized_imu()
    t=np.array([s['timestamp_ms'] for s in imu])/1000
    g=np.radians(np.array([s['gyro'] for s in imu]))
    a=np.array([s['accl'] for s in imu])
    return t,g,a

def align(u,v):
    u=u/np.linalg.norm(u); v=v/np.linalg.norm(v)
    c=np.cross(u,v); s=np.linalg.norm(c); d=u@v
    if s<1e-9: return np.eye(3) if d>0 else -np.eye(3)
    return rotvec_to_mat(c/s*np.arctan2(s,d))
